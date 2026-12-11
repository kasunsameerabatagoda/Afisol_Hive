using System.Text.RegularExpressions;
using HiveP.Application.DTOs;
using HiveP.Application.Interfaces;
using HiveP.DAL.Repositories;
using HiveP.Domain.Entities;

namespace HiveP.BLL.Services;

/// <summary>
/// Deterministic Permission & Scope Enforcer (N2, N3, N4, N5, N7, E5, E8, E9).
/// Enforces User ∩ CallingAgent (∩ TargetAgent) least-privilege rules via PostgreSQL Stored Procedures.
/// </summary>
public sealed class ScopeEnforcer : IScopeEnforcer
{
    private readonly PermissionBllService _permBll;
    private readonly PermissionDalRepository? _dal;
    private readonly McpToolBllService? _mcpToolBll;
    private readonly bool _allowInMemoryBaseline;

    public ScopeEnforcer(PermissionBllService permBll, PermissionDalRepository? dal = null, McpToolBllService? mcpToolBll = null, bool allowInMemoryBaseline = false)
    {
        _permBll = permBll;
        _dal = dal;
        _mcpToolBll = mcpToolBll;
        // Fail closed when no permission DAL is configured. The permissive
        // InMemory baseline is only enabled explicitly (Development demo mode).
        _allowInMemoryBaseline = allowInMemoryBaseline;
    }

    private ScopeEvaluationResult InMemoryFallback(string allowReason) =>
        _allowInMemoryBaseline
            ? new ScopeEvaluationResult(true, "", allowReason)
            : new ScopeEvaluationResult(
                false,
                "Security Scope Policy: permission store is not configured (default-deny).",
                "Scope DAL unavailable; denied by default (fail-closed).");

    public Task<bool> IsAdminAsync(int userId, CancellationToken ct = default)
        => _permBll.IsAdminAsync(userId, ct);

    public async Task<ScopeEvaluationResult> EnforceUserActionAsync(
        int userId,
        string module,
        string capability,
        string attemptedAction,
        string? explicitDepartment = null,
        CancellationToken ct = default)
    {
        if (_dal is null)
            return InMemoryFallback("InMemory baseline allow.");

        var (classifiedDept, _, _) = ClassifyRequest(attemptedAction);
        var dept = !string.IsNullOrWhiteSpace(explicitDepartment) ? explicitDepartment : classifiedDept;
        return await _dal.CheckAndLogScopeAsync("User", userId, userId, dept, module, capability, attemptedAction, dryRun: false, ct);
    }

    public async Task<ScopeEvaluationResult> EnforceUserAttachmentAsync(
        int userId,
        string fileName,
        string? contextText = null,
        bool isUpload = false,
        CancellationToken ct = default)
    {
        if (_dal is null)
            return InMemoryFallback("InMemory attachment allow.");

        var combined = $"{fileName} {contextText}".Trim();
        var (dept, mod, _) = ClassifyRequest(combined);
        var cap = dept is not null ? "accessFiles" : (isUpload ? "create" : "accessFiles");
        var effectiveMod = dept is not null ? mod : "chat_files";

        return await _dal.CheckAndLogScopeAsync("User", userId, userId, dept, effectiveMod, cap, $"Attachment: {fileName}", dryRun: false, ct);
    }

    public async Task<ScopeEvaluationResult> EnforceAgentPromptAsync(
        int initiatorUserId,
        string agentName,
        string prompt,
        CancellationToken ct = default)
    {
        if (_dal is null)
            return InMemoryFallback("InMemory agent allow.");

        var (dept, mod, cap) = ClassifyRequest(prompt);

        // N3: Check initiating human user's scope first when a department domain is targeted
        if (initiatorUserId > 0)
        {
            var userCheck = await _dal.CheckAndLogScopeAsync(
                "User", initiatorUserId, initiatorUserId, dept, mod, cap, $"Prompt to {agentName}: {prompt}", dryRun: false, ct);
            if (!userCheck.IsAllowed)
                return userCheck;
        }

        var agentId = await _dal.ResolveAgentIdByNameAsync(agentName, ct);
        if (agentId is null)
        {
            // Default-deny for unrecognized/unconfigured agents (N5)
            return new ScopeEvaluationResult(
                false,
                "Security Scope Policy: This AI Agent is not registered in the permission catalog (default-deny).",
                $"Unregistered agent '{agentName}'.");
        }

        // For department-locked strict agents, check against their scope even if prompt wasn't explicitly domain-tagged
        // when the user requests task/tool actions or cross-department data
        var agentCheck = await _dal.CheckAndLogScopeAsync(
            "Agent", agentId.Value, initiatorUserId, dept, mod, cap, $"Prompt: {prompt}", dryRun: false, ct);
        return agentCheck;
    }

    public async Task<ScopeEvaluationResult> EnforceAgentToolAsync(
        int initiatorUserId,
        string callingAgentName,
        string toolName,
        string actionSummary,
        string? targetAgentName = null,
        CancellationToken ct = default)
    {
        if (_dal is null)
            return InMemoryFallback("InMemory tool allow.");

        var (dept, mod, cap) = MapToolRequirement(toolName, actionSummary);
        var (summaryDept, summaryMod, _) = ClassifyRequest(actionSummary);

        McpToolDefinition? catalogTool = null;
        string? catalogDept = null;
        if (_mcpToolBll is not null)
        {
            var catalogTools = await _mcpToolBll.GetToolsAsync(ct);
            catalogTool = catalogTools.FirstOrDefault(t => string.Equals(t.ToolName, toolName, StringComparison.OrdinalIgnoreCase));
            if (catalogTool is not null)
            {
                catalogDept = ModuleKeyToDepartment(catalogTool.ModuleKey);
                if (catalogDept is not null)
                {
                    dept = catalogDept;
                    mod = catalogTool.ModuleKey;
                    cap = !string.IsNullOrWhiteSpace(catalogTool.RequiredCapability) ? catalogTool.RequiredCapability : cap;
                }
                else if (summaryDept is not null)
                {
                    dept = summaryDept;
                    mod = summaryMod;
                    cap = !string.IsNullOrWhiteSpace(catalogTool.RequiredCapability) ? catalogTool.RequiredCapability : cap;
                }
                else
                {
                    mod = !string.IsNullOrWhiteSpace(catalogTool.ModuleKey) ? catalogTool.ModuleKey : mod;
                    cap = !string.IsNullOrWhiteSpace(catalogTool.RequiredCapability) ? catalogTool.RequiredCapability : cap;
                }
            }
        }

        var hasDistinctSummaryDept = catalogDept is not null &&
            summaryDept is not null &&
            !string.Equals(summaryDept, catalogDept, StringComparison.OrdinalIgnoreCase);

        // 1. Check Initiator Human User (N3)
        if (initiatorUserId > 0)
        {
            var userRes = await _dal.CheckAndLogScopeAsync(
                "User", initiatorUserId, initiatorUserId, dept, mod, cap, $"Tool {toolName}: {actionSummary}", dryRun: false, ct);
            if (!userRes.IsAllowed)
                return userRes;

            if (hasDistinctSummaryDept)
            {
                var userSummaryRes = await _dal.CheckAndLogScopeAsync(
                    "User", initiatorUserId, initiatorUserId, summaryDept, summaryMod, cap, $"Tool {toolName}: {actionSummary}", dryRun: false, ct);
                if (!userSummaryRes.IsAllowed)
                    return userSummaryRes;
            }
        }

        // 2. Check Calling Agent
        var callingAgentId = await _dal.ResolveAgentIdByNameAsync(callingAgentName, ct);
        if (callingAgentId is null)
        {
            return new ScopeEvaluationResult(
                false,
                "Security Scope Policy: Calling AI Agent has no registered permission scope (default-deny).",
                $"Unregistered calling agent '{callingAgentName}'.");
        }

        var callingRes = await _dal.CheckAndLogScopeAsync(
            "Agent", callingAgentId.Value, initiatorUserId, dept, mod, cap, $"Tool {toolName}: {actionSummary}", dryRun: false, ct);
        if (!callingRes.IsAllowed)
            return callingRes;

        if (hasDistinctSummaryDept)
        {
            var callingSummaryRes = await _dal.CheckAndLogScopeAsync(
                "Agent", callingAgentId.Value, initiatorUserId, summaryDept, summaryMod, cap, $"Tool {toolName}: {actionSummary}", dryRun: false, ct);
            if (!callingSummaryRes.IsAllowed)
                return callingSummaryRes;
        }

        if (catalogTool is not null)
        {
            if (!catalogTool.Enabled)
            {
                await _dal.CheckAndLogScopeAsync(
                    "Agent",
                    callingAgentId.Value,
                    initiatorUserId,
                    dept,
                    mod,
                    cap,
                    $"Blocked disabled tool {toolName}: {actionSummary}",
                    dryRun: false,
                    ct);
                return new ScopeEvaluationResult(
                    false,
                    $"Tools & MCP Policy: Tool '{catalogTool.ToolName}' is currently disabled.",
                    $"Tool '{catalogTool.ToolName}' is disabled in Tools & MCP catalog.");
            }

            if (!string.IsNullOrWhiteSpace(catalogTool.AssignedAgentsCsv))
            {
                var assigned = catalogTool.AssignedAgentsCsv
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                var agentAllowed = assigned.Any(a =>
                    string.Equals(a, callingAgentName.Trim(), StringComparison.OrdinalIgnoreCase) ||
                    (string.Equals(callingAgentName.Trim(), "Sam", StringComparison.OrdinalIgnoreCase) && string.Equals(a, "BOB", StringComparison.OrdinalIgnoreCase)));
                if (!agentAllowed)
                {
                    await _dal.CheckAndLogScopeAsync(
                        "Agent",
                        callingAgentId.Value,
                        initiatorUserId,
                        dept,
                        mod,
                        cap,
                        $"Blocked unassigned tool {toolName} for {callingAgentName}: {actionSummary}",
                        dryRun: false,
                        ct);
                    return new ScopeEvaluationResult(
                        false,
                        $"Tools & MCP Policy: Agent '{callingAgentName}' is not assigned to tool '{catalogTool.ToolName}'.",
                        $"Agent '{callingAgentName}' is not bound to tool '{catalogTool.ToolName}'.");
                }
            }
        }

        // 3. On send_message delegation, prevent strict agent -> wider agent confused deputy (N3)
        if (!string.IsNullOrWhiteSpace(targetAgentName))
        {
            var agentScopes = await _permBll.GetScopesAsync("Agent", ct);
            var callingScope = agentScopes.FirstOrDefault(s =>
                string.Equals(s.DisplayName.Trim(), callingAgentName.Trim(), StringComparison.OrdinalIgnoreCase)
                || (string.Equals(callingAgentName, "Sam", StringComparison.OrdinalIgnoreCase) && string.Equals(s.DisplayName, "BOB", StringComparison.OrdinalIgnoreCase)));
            var targetScope = agentScopes.FirstOrDefault(s =>
                string.Equals(s.DisplayName.Trim(), targetAgentName.Trim(), StringComparison.OrdinalIgnoreCase)
                || (string.Equals(targetAgentName, "Sam", StringComparison.OrdinalIgnoreCase) && string.Equals(s.DisplayName, "BOB", StringComparison.OrdinalIgnoreCase)));

            if (callingScope is not null && (callingScope.StrictScopeEnforcement || !callingScope.ModuleCapabilities.ChatFiles.CrossDepartment))
            {
                var targetWider = targetScope is null
                    || !targetScope.StrictScopeEnforcement
                    || targetScope.AllowedDepartments.Any(td => !callingScope.AllowedDepartments.Contains(td, StringComparer.OrdinalIgnoreCase));
                if (targetWider)
                {
                    await _dal.CheckAndLogScopeAsync(
                        "Agent",
                        callingAgentId.Value,
                        initiatorUserId,
                        dept ?? "Cross-Department",
                        "chat_files",
                        "crossDepartment",
                        $"Blocked delegation {callingAgentName} -> {targetAgentName}: {actionSummary}",
                        dryRun: false,
                        ct);
                    return new ScopeEvaluationResult(
                        false,
                        callingScope.BlockedResponseTemplate,
                        $"Strict-scoped agent '{callingAgentName}' cannot delegate to wider-scoped agent '{targetAgentName}' (N3).");
                }
            }

            var targetAgentId = await _dal.ResolveAgentIdByNameAsync(targetAgentName, ct);
            if (targetAgentId is null)
            {
                return new ScopeEvaluationResult(
                    false,
                    "Security Scope Policy: Target AI Agent is not registered in the permission catalog.",
                    $"Unregistered target agent '{targetAgentName}'.");
            }

            var targetRes = await _dal.CheckAndLogScopeAsync(
                "Agent", targetAgentId.Value, initiatorUserId, dept, mod, cap, $"Delegated {toolName} from {callingAgentName}: {actionSummary}", dryRun: false, ct);
            if (!targetRes.IsAllowed)
                return targetRes;
        }

        return callingRes;
    }

    public async Task<string> GetAgentScopeSummaryAsync(string agentName, CancellationToken ct = default)
    {
        var scopes = await _permBll.GetScopesAsync("Agent", ct);
        var match = scopes.FirstOrDefault(s =>
            string.Equals(s.DisplayName.Trim(), agentName.Trim(), StringComparison.OrdinalIgnoreCase)
            || (string.Equals(agentName, "Sam", StringComparison.OrdinalIgnoreCase) && string.Equals(s.DisplayName, "BOB", StringComparison.OrdinalIgnoreCase)));

        if (match is null || !match.IsConfigured)
            return "STRICT DEFAULT-DENY: You have no configured department permissions. Only answer simple read-only greetings and refuse tool/file/department actions.";

        var deptsText = match.AllowedDepartments.Count > 0 ? string.Join(", ", match.AllowedDepartments) : "None";
        return $"SCOPE POLICY: Preset='{match.PresetName}', AllowedDepartments=[{deptsText}], Strict={match.StrictScopeEnforcement}. " +
               $"If asked about any other department or denied capability, refuse and reply: '{match.BlockedResponseTemplate}'";
    }

    public static (string? Department, string Module, string Capability) ClassifyRequest(string? text)
    {
        var raw = (text ?? string.Empty).ToLowerInvariant();

        string? dept = null;
        string module = "chat_files";

        if (Regex.IsMatch(raw, @"\b(finance|financial|invoice|invoices|budget|budgets|expense|expenses|accounting|ledger|payment|payments|tax|reimbursement|payroll|billing|purchase\s+order|balance\s+sheet|revenue|profit|money|payout|payouts|salary|salaries|compensation|vendor|quarter|q[1-4]\s+(?:numbers|spend|accounts|report))\b"))
        {
            dept = "Finance Department";
            module = "finance";
        }
        else if (Regex.IsMatch(raw, @"\b(hr|human\s+resources?|leave|annual\s+leave|sick\s+leave|vacation|onboarding|offboarding|employee\s+records?|recruitment|hiring|candidate|attendance|appraisal|payslip|benefits|staff\s+policy)\b"))
        {
            dept = "HR Department";
            module = "hr";
        }
        else if (Regex.IsMatch(raw, @"\b(it\s+department|it\s+support|server|firewall|vpn|deploy|deployment|access\s+key|database|postgresql|postgres|network|infrastructure|iis|ssl|tls|password\s+reset|sysadmin)\b"))
        {
            dept = "IT Department";
            module = "it";
        }
        else if (Regex.IsMatch(raw, @"\b(marketing|campaign|campaigns|lead|leads|brand|social\s+media|ad\s+spend|promotion|seo|newsletter|outreach)\b"))
        {
            dept = "Marketing Department";
            module = "marketing";
        }
        else if (Regex.IsMatch(raw, @"\b(task|tasks|assign|reassign|backlog|sprint|workload|schedule)\b"))
        {
            module = "tasks";
        }

        string cap = "read";
        if (Regex.IsMatch(raw, @"\b(update|edit|change|assign|reassign|complete|close|mark|approve|reject|set|rotate|optimize)\b"))
            cap = "update";
        else if (Regex.IsMatch(raw, @"\b(create|add|new|open|generate|submit|schedule|post)\b"))
            cap = "create";
        else if (Regex.IsMatch(raw, @"\b(run|execute|export|delete|remove|send\s+message|delegate)\b"))
            cap = "executeTools";
        else if (Regex.IsMatch(raw, @"\b(file|attachment|attached|pdf|document|upload|download|image)\b"))
            cap = "accessFiles";

        return (dept, module, cap);
    }

    private static (string? Department, string Module, string Capability) MapToolRequirement(string toolName, string actionSummary)
    {
        var (dept, _, _) = ClassifyRequest(actionSummary);
        var lowerTool = toolName.ToLowerInvariant();
        if (dept is not null)
        {
            var deptMod = dept switch
            {
                "HR Department" => "hr",
                "Finance Department" => "finance",
                "IT Department" => "it",
                "Marketing Department" => "marketing",
                _ => "tasks"
            };
            var deptCap = lowerTool switch
            {
                "create_task" or "hive_create_task" => "create",
                "update_task" or "hive_update_task" => "update",
                "hive_list_tasks" or "hive_list_agents" => "read",
                _ => "executeTools"
            };
            return (dept, deptMod, deptCap);
        }

        return lowerTool switch
        {
            "create_task" or "hive_create_task" => (null, "tasks", "create"),
            "update_task" or "delete_task" or "hive_update_task" => (null, "tasks", "update"),
            "hive_list_tasks" => (null, "tasks", "read"),
            "hive_list_agents" => (null, "chat_files", "read"),
            "optimize_workload" => (null, "tasks", "executeTools"),
            "send_message" or "hive_send_agent_message" => (null, "chat_files", "executeTools"),
            _ => (null, "chat_files", "executeTools")
        };
    }

    private static string? ModuleKeyToDepartment(string? moduleKey) => (moduleKey ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "hr" => "HR Department",
        "finance" => "Finance Department",
        "it" => "IT Department",
        "marketing" => "Marketing Department",
        _ => null
    };
}
