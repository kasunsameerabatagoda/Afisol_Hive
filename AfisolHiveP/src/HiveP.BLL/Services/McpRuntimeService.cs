using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using HiveP.Application.DTOs;
using HiveP.Application.Interfaces;
using HiveP.Domain.Entities;
using HiveP.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;

namespace HiveP.BLL.Services;

/// <summary>
/// Runtime MCP orchestrator for live JSON-RPC 2.0 server sync/invocation and inbound A2A/ERP tool execution.
/// </summary>
public sealed class McpRuntimeService : IMcpRuntimeService
{
    private const int MaxSyncPayloadBytes = 1024 * 1024; // 1 MB
    private const int MaxToolOutputChars = 64 * 1024;   // 64 KB
    private const int MaxInboundMessageChars = 16000;

    private readonly McpToolBllService _toolBll;
    private readonly AccessKeyBllService _accessKeys;
    private readonly IScopeEnforcer _scopeEnforcer;
    private readonly IAgentStore _agentStore;
    private readonly ITaskStore _taskStore;
    private readonly IChatStore _chatStore;
    private readonly IServiceProvider _serviceProvider;
    private readonly IRealtimeNotifier? _notifier;
    private readonly PermissionBllService? _permBll;
    private readonly HttpClient? _httpClient;

    public McpRuntimeService(
        McpToolBllService toolBll,
        AccessKeyBllService accessKeys,
        IScopeEnforcer scopeEnforcer,
        IAgentStore agentStore,
        ITaskStore taskStore,
        IChatStore chatStore,
        IServiceProvider serviceProvider,
        IRealtimeNotifier? notifier = null,
        PermissionBllService? permBll = null,
        HttpClient? httpClient = null)
    {
        _toolBll = toolBll;
        _accessKeys = accessKeys;
        _scopeEnforcer = scopeEnforcer;
        _agentStore = agentStore;
        _taskStore = taskStore;
        _chatStore = chatStore;
        _serviceProvider = serviceProvider;
        _notifier = notifier;
        _permBll = permBll;
        _httpClient = httpClient;
    }

    public Task<McpBearerAuthContext?> AuthenticateMcpBearerAsync(string rawToken, CancellationToken ct = default)
        => _accessKeys.ValidateBearerTokenAsync(rawToken, ct);

    public async Task<McpServerTestSyncResult?> TestAndSyncServerAsync(int serverId, CancellationToken ct = default)
    {
        if (serverId <= 0)
            throw new ArgumentException("Server ID must be greater than zero.", nameof(serverId));

        var servers = await _toolBll.GetServersAsync(ct);
        var server = servers.FirstOrDefault(s => s.Id == serverId);
        if (server is null) return null;

        if (string.Equals(server.Transport, "Stdio", StringComparison.Ordinal))
            return await _toolBll.TestAndSyncServerAsync(serverId, ct);

        var now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'");
        var existingTools = await _toolBll.GetToolsAsync(ct);
        var existingCount = existingTools.Count(t => t.ServerId == serverId);

        string? bearerToken = null;
        if (server.AccessKeyId is > 0)
        {
            bearerToken = await _accessKeys.GetActiveSecretByIdAsync(server.AccessKeyId.Value, ct);
            if (string.IsNullOrWhiteSpace(bearerToken))
            {
                const string missingSecretHealth = "Linked credential is missing, revoked, or expired";
                await _toolBll.UpdateServerHealthInternalAsync(serverId, "Disconnected", missingSecretHealth, now, ct);
                return new McpServerTestSyncResult(serverId, "Disconnected", missingSecretHealth, now, missingSecretHealth, existingCount);
            }
        }

        try
        {
            var uri = await _toolBll.ValidateHttpEndpointAsync(server.EndpointOrCommand, resolveDns: true, ct);
            var timeout = TimeSpan.FromSeconds(Math.Clamp(server.TimeoutSeconds, 5, 120));
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(timeout);

            SocketsHttpHandler? ownedHandler = null;
            HttpClient client;
            bool ownsClient = false;
            if (_httpClient is not null)
            {
                client = _httpClient;
            }
            else
            {
                ownedHandler = McpToolBllService.CreateSsrfSafeHandler(_toolBll.AllowPrivateEndpoints);
                client = new HttpClient(ownedHandler) { Timeout = timeout };
                ownsClient = true;
            }

            try
            {
                var initPayload = JsonSerializer.Serialize(new
                {
                    jsonrpc = "2.0",
                    id = 1,
                    method = "initialize",
                    @params = new
                    {
                        protocolVersion = "2025-03-26",
                        capabilities = new { },
                        clientInfo = new { name = "AFISOL.Hive", version = "1.0.0" }
                    }
                });

                var initResp = await SendJsonRpcPostAsync(client, uri, initPayload, bearerToken, sessionId: null, timeoutCts.Token);
                if (initResp.StatusCode >= 500)
                {
                    var errHealth = $"HTTP {initResp.StatusCode} • Server error";
                    await _toolBll.UpdateServerHealthInternalAsync(serverId, "Disconnected", errHealth, now, ct);
                    return new McpServerTestSyncResult(serverId, "Disconnected", errHealth, now, $"Endpoint returned HTTP {initResp.StatusCode}.", existingCount);
                }
                if (initResp.StatusCode is 401 or 403)
                {
                    var authHealth = $"HTTP {initResp.StatusCode} • Authentication failed";
                    await _toolBll.UpdateServerHealthInternalAsync(serverId, "Disconnected", authHealth, now, ct);
                    return new McpServerTestSyncResult(serverId, "Disconnected", authHealth, now, $"Endpoint rejected credentials (HTTP {initResp.StatusCode}).", existingCount);
                }

                var sessionId = initResp.SessionId;
                await SendBestEffortNotificationAsync(client, uri, bearerToken, sessionId, timeoutCts.Token);

                var listPayload = JsonSerializer.Serialize(new
                {
                    jsonrpc = "2.0",
                    id = 2,
                    method = "tools/list",
                    @params = new { }
                });
                var listResp = await SendJsonRpcPostAsync(client, uri, listPayload, bearerToken, sessionId, timeoutCts.Token);
                if (listResp.StatusCode is >= 200 and < 300 && TryExtractToolsArray(listResp.Body, out var discoveredTools))
                {
                    var syncedCount = 0;
                    foreach (var toolElem in discoveredTools)
                    {
                        if (!toolElem.TryGetProperty("name", out var nameProp) || nameProp.ValueKind != JsonValueKind.String)
                            continue;
                        var toolName = nameProp.GetString()?.Trim() ?? string.Empty;
                        if (!McpToolBllService.IsValidToolName(toolName))
                            continue;

                        var desc = toolElem.TryGetProperty("description", out var descProp) && descProp.ValueKind == JsonValueKind.String
                            ? (descProp.GetString() ?? string.Empty)
                            : string.Empty;
                        var schemaJson = toolElem.TryGetProperty("inputSchema", out var schemaProp) && schemaProp.ValueKind == JsonValueKind.Object
                            ? schemaProp.GetRawText()
                            : "{}";

                        await _toolBll.UpsertSyncedMcpToolAsync(
                            serverId,
                            server.Name,
                            toolName,
                            desc,
                            schemaJson,
                            server.DefaultModule,
                            server.AllowedAgentsCsv,
                            ct);
                        syncedCount++;
                    }

                    var totalForServer = (await _toolBll.GetToolsAsync(ct)).Count(t => t.ServerId == serverId);
                    var syncHealth = $"HTTP 200 • Synced {syncedCount} tool(s)";
                    await _toolBll.UpdateServerHealthInternalAsync(serverId, "Connected", syncHealth, now, ct);
                    return new McpServerTestSyncResult(serverId, "Connected", syncHealth, now, $"Synced {syncedCount} tool(s) from MCP server.", totalForServer);
                }

                var fallbackStatus = listResp.StatusCode > 0 ? listResp.StatusCode : initResp.StatusCode;
                if (fallbackStatus is >= 200 and < 500)
                {
                    var health = $"HTTP {fallbackStatus} • Reachable";
                    await _toolBll.UpdateServerHealthInternalAsync(serverId, "Connected", health, now, ct);
                    return new McpServerTestSyncResult(serverId, "Connected", health, now, $"Endpoint reachable (HTTP {fallbackStatus}); no MCP tools list returned.", existingCount);
                }

                var listErrHealth = $"HTTP {fallbackStatus} • Server error";
                await _toolBll.UpdateServerHealthInternalAsync(serverId, "Disconnected", listErrHealth, now, ct);
                return new McpServerTestSyncResult(serverId, "Disconnected", listErrHealth, now, $"Endpoint returned HTTP {fallbackStatus}.", existingCount);
            }
            finally
            {
                if (ownsClient) client.Dispose();
                ownedHandler?.Dispose();
            }
        }
        catch (ArgumentException ex)
        {
            var health = $"Blocked by SSRF policy: {ex.Message}";
            await _toolBll.UpdateServerHealthInternalAsync(serverId, "Disconnected", health, now, ct);
            return new McpServerTestSyncResult(serverId, "Disconnected", health, now, ex.Message, existingCount);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            var health = $"Timed out after {server.TimeoutSeconds}s";
            await _toolBll.UpdateServerHealthInternalAsync(serverId, "Disconnected", health, now, ct);
            return new McpServerTestSyncResult(serverId, "Disconnected", health, now, health, existingCount);
        }
        catch (Exception ex) when (ex is HttpRequestException or SocketException)
        {
            var health = $"Unreachable: {ex.Message}";
            await _toolBll.UpdateServerHealthInternalAsync(serverId, "Disconnected", health, now, ct);
            return new McpServerTestSyncResult(serverId, "Disconnected", health, now, ex.Message, existingCount);
        }
    }

    public async Task<McpToolExecutionResult> InvokeMcpToolAsync(
        int toolId,
        JsonElement arguments,
        int initiatorUserId,
        string callingAgentName,
        bool userConfirmed,
        CancellationToken ct = default)
    {
        var tools = await _toolBll.GetToolsAsync(ct);
        var tool = tools.FirstOrDefault(t => t.Id == toolId);
        return await InvokeResolvedToolAsync(tool, $"#{toolId}", arguments, initiatorUserId, callingAgentName, userConfirmed, ct);
    }

    public async Task<McpToolExecutionResult> InvokeMcpToolByNameAsync(
        string toolName,
        JsonElement arguments,
        int initiatorUserId,
        string callingAgentName,
        bool userConfirmed,
        CancellationToken ct = default)
    {
        var cleanName = toolName?.Trim() ?? string.Empty;
        if (!McpToolBllService.IsValidToolName(cleanName))
            return new McpToolExecutionResult(true, false, false, string.Empty, "Invalid MCP tool name.");

        var tools = await _toolBll.GetToolsAsync(ct);
        var tool = tools.FirstOrDefault(t => string.Equals(t.ToolName, cleanName, StringComparison.OrdinalIgnoreCase));
        return await InvokeResolvedToolAsync(tool, cleanName, arguments, initiatorUserId, callingAgentName, userConfirmed, ct);
    }

    private async Task<McpToolExecutionResult> InvokeResolvedToolAsync(
        McpToolDefinition? tool,
        string requestedName,
        JsonElement arguments,
        int initiatorUserId,
        string callingAgentName,
        bool userConfirmed,
        CancellationToken ct)
    {
        if (tool is null)
            return new McpToolExecutionResult(true, false, false, string.Empty, $"MCP tool '{requestedName}' was not found in the Tools & MCP catalog.");

        var scopeCheck = await _scopeEnforcer.EnforceAgentToolAsync(
            initiatorUserId,
            callingAgentName,
            tool.ToolName,
            $"Invoke MCP tool {tool.ToolName}",
            targetAgentName: null,
            ct);
        if (!scopeCheck.IsAllowed)
            return new McpToolExecutionResult(false, false, false, $"{callingAgentName}: {scopeCheck.BlockedResponse}", scopeCheck.Reason, scopeCheck.Reason);

        if (string.Equals(tool.ApprovalPolicy, "Require User Confirmation in Chat", StringComparison.OrdinalIgnoreCase) && !userConfirmed)
        {
            return new McpToolExecutionResult(
                IsAllowed: true,
                RequiresConfirmation: true,
                IsSuccess: false,
                Content: $"Tool `{tool.ToolName}` requires confirmation before execution. Re-run with `/mcp {tool.ToolName} confirm {{...}}`.",
                ErrorMessage: "User confirmation required.");
        }

        if (tool.ServerId is null or <= 0)
        {
            if (tool.IsSystemTool)
                return await ExecuteSystemToolFromMcpAsync(tool.ToolName, arguments, initiatorUserId, ct);

            return new McpToolExecutionResult(true, false, false, string.Empty, $"Tool '{tool.ToolName}' is not linked to an external MCP server.");
        }

        var servers = await _toolBll.GetServersAsync(ct);
        var server = servers.FirstOrDefault(s => s.Id == tool.ServerId.Value);
        if (server is null)
            return new McpToolExecutionResult(true, false, false, string.Empty, $"Parent MCP server for '{tool.ToolName}' was not found.");

        if (string.Equals(server.Status, "Disabled", StringComparison.OrdinalIgnoreCase))
            return new McpToolExecutionResult(false, false, false, $"MCP server '{server.Name}' is currently disabled.", "Server is disabled.", "Server disabled");

        if (!string.IsNullOrWhiteSpace(server.AllowedAgentsCsv))
        {
            var allowed = server.AllowedAgentsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (!allowed.Any(a => string.Equals(a, callingAgentName.Trim(), StringComparison.OrdinalIgnoreCase)))
                return new McpToolExecutionResult(false, false, false, $"Agent '{callingAgentName}' is not allowed on MCP server '{server.Name}'.", "Agent not allowed on MCP server.", "Server agent restriction");
        }

        if (string.Equals(server.Transport, "Stdio", StringComparison.Ordinal))
            return new McpToolExecutionResult(true, false, false, string.Empty, "Stdio subprocess execution is disabled by security policy. Configure a Streamable HTTP or SSE MCP server.");

        string? bearerToken = null;
        if (server.AccessKeyId is > 0)
        {
            bearerToken = await _accessKeys.GetActiveSecretByIdAsync(server.AccessKeyId.Value, ct);
            if (string.IsNullOrWhiteSpace(bearerToken))
                return new McpToolExecutionResult(true, false, false, string.Empty, "Linked MCP credential is missing, revoked, or expired.");
        }

        try
        {
            var uri = await _toolBll.ValidateHttpEndpointAsync(server.EndpointOrCommand, resolveDns: true, ct);
            var timeout = TimeSpan.FromSeconds(Math.Clamp(server.TimeoutSeconds, 5, 120));
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(timeout);

            SocketsHttpHandler? ownedHandler = null;
            HttpClient client;
            bool ownsClient = false;
            if (_httpClient is not null)
            {
                client = _httpClient;
            }
            else
            {
                ownedHandler = McpToolBllService.CreateSsrfSafeHandler(_toolBll.AllowPrivateEndpoints);
                client = new HttpClient(ownedHandler) { Timeout = timeout };
                ownsClient = true;
            }

            try
            {
                var initPayload = JsonSerializer.Serialize(new
                {
                    jsonrpc = "2.0",
                    id = 1,
                    method = "initialize",
                    @params = new
                    {
                        protocolVersion = "2025-03-26",
                        capabilities = new { },
                        clientInfo = new { name = "AFISOL.Hive", version = "1.0.0" }
                    }
                });
                var initResp = await SendJsonRpcPostAsync(client, uri, initPayload, bearerToken, null, timeoutCts.Token);
                if (initResp.StatusCode >= 400)
                    return new McpToolExecutionResult(true, false, false, string.Empty, $"MCP server '{server.Name}' rejected initialize with HTTP {initResp.StatusCode}.");

                await SendBestEffortNotificationAsync(client, uri, bearerToken, initResp.SessionId, timeoutCts.Token);

                var normalizedArgs = arguments.ValueKind == JsonValueKind.Object ? arguments : JsonDocument.Parse("{}").RootElement;
                var callPayload = JsonSerializer.Serialize(new
                {
                    jsonrpc = "2.0",
                    id = 2,
                    method = "tools/call",
                    @params = new
                    {
                        name = tool.ToolName,
                        arguments = normalizedArgs
                    }
                });

                var callResp = await SendJsonRpcPostAsync(client, uri, callPayload, bearerToken, initResp.SessionId, timeoutCts.Token);
                if (callResp.StatusCode < 200 || callResp.StatusCode >= 300)
                    return new McpToolExecutionResult(true, false, false, string.Empty, $"MCP tool call failed with HTTP {callResp.StatusCode}.");

                var (isRpcError, textOutput) = ExtractToolCallOutput(callResp.Body);
                var wrapped = WrapUntrustedOutput(tool.ToolName, textOutput);
                return new McpToolExecutionResult(true, false, !isRpcError, wrapped, isRpcError ? wrapped : null);
            }
            finally
            {
                if (ownsClient) client.Dispose();
                ownedHandler?.Dispose();
            }
        }
        catch (ArgumentException ex)
        {
            return new McpToolExecutionResult(true, false, false, string.Empty, $"Blocked by SSRF policy: {ex.Message}");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new McpToolExecutionResult(true, false, false, string.Empty, $"MCP server timed out after {server.TimeoutSeconds}s.");
        }
        catch (Exception ex) when (ex is HttpRequestException or SocketException)
        {
            return new McpToolExecutionResult(true, false, false, string.Empty, $"MCP server unreachable: {ex.Message}");
        }
    }

    public async Task<McpToolExecutionResult> ExecuteInboundHiveToolAsync(
        McpBearerAuthContext authContext,
        string toolName,
        JsonElement arguments,
        CancellationToken ct = default)
    {
        if (authContext is null || string.IsNullOrWhiteSpace(authContext.AgentName))
            return new McpToolExecutionResult(false, false, false, "Unauthorized MCP caller.", "Unauthorized.", "Missing agent identity");

        var cleanTool = toolName?.Trim() ?? string.Empty;
        switch (cleanTool.ToLowerInvariant())
        {
            case "hive_list_agents":
            {
                var scope = await _scopeEnforcer.EnforceAgentToolAsync(0, authContext.AgentName, "hive_list_agents", "List Hive AI agents", null, ct);
                if (!scope.IsAllowed)
                    return new McpToolExecutionResult(false, false, false, scope.BlockedResponse, scope.BlockedResponse, scope.Reason);

                var agents = (await _agentStore.GetAgentsAsync(ct))
                    .Where(a => a.IsEnabled)
                    .Select(a => new { a.Id, a.Name, a.AgentType, a.Provider, a.Description, a.IsEnabled })
                    .ToList();
                return new McpToolExecutionResult(true, false, true, JsonSerializer.Serialize(agents));
            }

            case "hive_send_agent_message":
            {
                var targetName = ReadStringArg(arguments, "target_agent_name");
                var message = ReadStringArg(arguments, "message");
                if (string.IsNullOrWhiteSpace(targetName) || string.IsNullOrWhiteSpace(message))
                    return new McpToolExecutionResult(true, false, false, string.Empty, "Both 'target_agent_name' and 'message' are required.");
                if (message.Length > MaxInboundMessageChars)
                    return new McpToolExecutionResult(true, false, false, string.Empty, $"Message cannot exceed {MaxInboundMessageChars} characters.");

                var agents = await _agentStore.GetAgentsAsync(ct);
                var targetAgent = agents.FirstOrDefault(a => a.IsEnabled && string.Equals(a.Name.Trim(), targetName.Trim(), StringComparison.OrdinalIgnoreCase));
                if (targetAgent is null)
                    return new McpToolExecutionResult(true, false, false, string.Empty, $"Target agent '{targetName}' was not found or is disabled.");

                var scope = await _scopeEnforcer.EnforceAgentToolAsync(0, authContext.AgentName, "send_message", message, targetAgent.Name, ct);
                if (!scope.IsAllowed)
                    return new McpToolExecutionResult(false, false, false, scope.BlockedResponse, scope.BlockedResponse, scope.Reason);

                var targetPromptCheck = await _scopeEnforcer.EnforceAgentPromptAsync(0, targetAgent.Name, message.Trim(), ct);
                if (!targetPromptCheck.IsAllowed)
                    return new McpToolExecutionResult(false, false, false, targetPromptCheck.BlockedResponse, targetPromptCheck.BlockedResponse, targetPromptCheck.Reason);

                var users = await _chatStore.SearchUsersAsync(string.Empty, ct);
                var defaultAgent = await _chatStore.GetDefaultAgentUserAsync(ct);
                var callerUser = users.FirstOrDefault(u => u.IsAgent && string.Equals(u.DisplayName.Trim(), authContext.AgentName.Trim(), StringComparison.OrdinalIgnoreCase))
                    ?? defaultAgent;
                var targetUser = users.FirstOrDefault(u => u.IsAgent && string.Equals(u.DisplayName.Trim(), targetAgent.Name.Trim(), StringComparison.OrdinalIgnoreCase))
                    ?? (targetAgent.Name.Contains("Gemini", StringComparison.OrdinalIgnoreCase)
                        ? await _chatStore.GetAgentUserByKindAsync(AgentKind.Gemini, ct)
                        : null)
                    ?? defaultAgent;

                var targetChats = await _chatStore.GetUserChatsAsync(targetUser.Id, ct);
                var directChat = targetChats.FirstOrDefault(c =>
                    c.Type == ChatType.Direct &&
                    c.Name.Contains(authContext.AgentName, StringComparison.OrdinalIgnoreCase) &&
                    c.Name.Contains(targetAgent.Name, StringComparison.OrdinalIgnoreCase));

                if (directChat is null)
                {
                    directChat = await _chatStore.CreateChatAsync(
                        ChatType.Direct,
                        $"{targetAgent.Name} ({authContext.AgentName})",
                        callerUser.Id,
                        new[] { targetUser.Id },
                        ct);
                }

                var sentMsg = await _chatStore.AddMessageAsync(directChat.Id, callerUser.Id, message.Trim(), ct: ct);
                var sentDto = await _chatStore.GetMessageDtoAsync(sentMsg.Id, ct);
                if (sentDto is not null && _notifier is not null && targetUser.Id != callerUser.Id)
                    await _notifier.NotifyMessageAsync(directChat.Id, targetUser.Id, sentDto, ct);

                var targetKind = targetAgent.Name.Equals("Gemini", StringComparison.OrdinalIgnoreCase) ||
                                 targetAgent.Provider.Contains("Gemini", StringComparison.OrdinalIgnoreCase)
                    ? AgentKind.Gemini
                    : (targetUser.AgentKind ?? AgentKind.Bob);

                var agentServices = _serviceProvider.GetServices<IAgentService>().ToList();
                var targetService = agentServices.FirstOrDefault(s => s.Kind == targetKind)
                    ?? agentServices.FirstOrDefault(s => s.Kind == AgentKind.Bob);

                if (targetService is null)
                    return new McpToolExecutionResult(true, false, false, string.Empty, "No agent runtime handler is registered.");

                var recent = await _chatStore.GetMessagesAsync(directChat.Id, limit: 20, ct: ct);
                var targetCtx = new AgentContext(
                    directChat.Id,
                    sentMsg.Id,
                    message.Trim(),
                    recent,
                    ReplyToMessageId: null,
                    SenderId: callerUser.Id,
                    SenderName: authContext.AgentName,
                    AgentUserId: targetUser.Id,
                    AgentName: targetAgent.Name,
                    AgentKind: targetKind,
                    InitiatorUserId: 0);

                var reply = await targetService.ReplyAsync(targetCtx, ct);
                var replyMsg = await _chatStore.AddMessageAsync(directChat.Id, targetUser.Id, reply.Content, sentMsg.Id, ct: ct);
                var replyDto = await _chatStore.GetMessageDtoAsync(replyMsg.Id, ct);
                if (replyDto is not null && _notifier is not null && callerUser.Id != targetUser.Id)
                    await _notifier.NotifyMessageAsync(directChat.Id, callerUser.Id, replyDto, ct);

                return new McpToolExecutionResult(
                    true,
                    false,
                    true,
                    JsonSerializer.Serialize(new
                    {
                        chatId = directChat.Id,
                        fromAgent = authContext.AgentName,
                        targetAgent = targetAgent.Name,
                        messageId = sentMsg.Id,
                        replyMessageId = replyMsg.Id,
                        reply = reply.Content,
                        modelUsed = reply.ModelUsed
                    }));
            }

            case "hive_list_tasks":
            {
                var statusFilter = ReadStringArg(arguments, "status");
                var assigneeFilter = ReadStringArg(arguments, "assignee_name");

                PermissionScopeDto? callerScope = null;
                if (_permBll is not null)
                {
                    var agentScopes = await _permBll.GetScopesAsync("Agent", ct);
                    callerScope = agentScopes.FirstOrDefault(s =>
                        string.Equals(s.DisplayName.Trim(), authContext.AgentName.Trim(), StringComparison.OrdinalIgnoreCase) ||
                        (string.Equals(authContext.AgentName.Trim(), "Sam", StringComparison.OrdinalIgnoreCase) && string.Equals(s.DisplayName.Trim(), "BOB", StringComparison.OrdinalIgnoreCase)));

                    if (callerScope is null || !callerScope.IsConfigured || !callerScope.IsActive)
                        return new McpToolExecutionResult(false, false, false, "Security Scope Policy: Calling AI Agent has no active configured permission scope.", "Unconfigured or inactive agent scope.", "No active scope");

                    if (!callerScope.ModuleCapabilities.Tasks.Read)
                        return new McpToolExecutionResult(false, false, false, callerScope.BlockedResponseTemplate, $"Capability tasks.read is denied for agent '{authContext.AgentName}'.", "tasks.read denied");
                }

                var rawListSummary = $"List tasks {statusFilter} {assigneeFilter}".Trim();
                var filterDept = ScopeEnforcer.ClassifyRequest($"{statusFilter} {assigneeFilter}").Department;
                var scopeSummary = filterDept is null &&
                                   callerScope is { StrictScopeEnforcement: true } &&
                                   callerScope.AllowedDepartments.Count is > 0 and < 4
                    ? $"List {callerScope.AllowedDepartments[0]} tasks {statusFilter} {assigneeFilter}".Trim()
                    : rawListSummary;

                var scope = await _scopeEnforcer.EnforceAgentToolAsync(0, authContext.AgentName, "hive_list_tasks", scopeSummary, null, ct);
                if (!scope.IsAllowed)
                    return new McpToolExecutionResult(false, false, false, scope.BlockedResponse, scope.BlockedResponse, scope.Reason);

                var tasks = await _taskStore.GetTasksAsync(ct);
                IEnumerable<ProjectTask> query = tasks;
                if (callerScope is not null)
                {
                    query = query.Where(t =>
                    {
                        var (taskDept, _, _) = ScopeEnforcer.ClassifyRequest(t.Title);
                        return taskDept is null || callerScope.AllowedDepartments.Contains(taskDept, StringComparer.OrdinalIgnoreCase);
                    });
                }

                if (!string.IsNullOrWhiteSpace(statusFilter) && Enum.TryParse<TaskWorkflowStatus>(statusFilter.Replace(" ", ""), true, out var st))
                    query = query.Where(t => t.Status == st);

                if (!string.IsNullOrWhiteSpace(assigneeFilter))
                {
                    var matchingUsers = await _chatStore.SearchUsersAsync(assigneeFilter, ct);
                    var matchingIds = matchingUsers.Where(u => !u.IsAgent).Select(u => u.Id).ToHashSet();
                    query = query.Where(t => t.AssigneeId.HasValue && matchingIds.Contains(t.AssigneeId.Value));
                }

                var result = query.Select(t => new
                {
                    t.Id,
                    t.Title,
                    status = t.Status.ToString(),
                    priority = t.Priority.ToString(),
                    t.AssigneeId,
                    t.StartDay,
                    t.DurationDays,
                    t.EstimatedHours
                }).ToList();

                return new McpToolExecutionResult(true, false, true, JsonSerializer.Serialize(result));
            }

            case "hive_create_task":
            {
                var title = ReadStringArg(arguments, "title")?.Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(title) || title.Length > 300)
                    return new McpToolExecutionResult(true, false, false, string.Empty, "Task 'title' is required and must be at most 300 characters.");

                var scope = await _scopeEnforcer.EnforceAgentToolAsync(0, authContext.AgentName, "create_task", title, null, ct);
                if (!scope.IsAllowed)
                    return new McpToolExecutionResult(false, false, false, scope.BlockedResponse, scope.BlockedResponse, scope.Reason);

                var prioRaw = ReadStringArg(arguments, "priority");
                var priority = Enum.TryParse<TaskPriority>(prioRaw, true, out var parsedPrio) ? parsedPrio : TaskPriority.Normal;
                var assigneeName = ReadStringArg(arguments, "assignee_name");
                int? assigneeId = null;
                if (!string.IsNullOrWhiteSpace(assigneeName))
                {
                    var matches = await _chatStore.SearchUsersAsync(assigneeName.Trim(), ct);
                    assigneeId = matches.FirstOrDefault(u => !u.IsAgent)?.Id;
                }

                var created = await _taskStore.CreateTaskAsync(title, priority, assigneeId, 1, 3, 8, null, ct);
                if (_notifier is not null)
                    await _notifier.NotifyTaskUpdatedAsync(created, ct);

                return new McpToolExecutionResult(
                    true,
                    false,
                    true,
                    JsonSerializer.Serialize(new
                    {
                        created.Id,
                        created.Title,
                        status = created.Status.ToString(),
                        priority = created.Priority.ToString(),
                        created.AssigneeId
                    }));
            }

            case "hive_update_task":
            {
                int? taskId = arguments.ValueKind == JsonValueKind.Object &&
                              arguments.TryGetProperty("task_id", out var idProp) &&
                              idProp.ValueKind == JsonValueKind.Number &&
                              idProp.TryGetInt32(out var parsedId)
                    ? parsedId
                    : null;
                var taskTitle = ReadStringArg(arguments, "task_title");
                var statusRaw = ReadStringArg(arguments, "status");

                var tasks = await _taskStore.GetTasksAsync(ct);
                var matched = taskId is > 0
                    ? tasks.FirstOrDefault(t => t.Id == taskId.Value)
                    : (!string.IsNullOrWhiteSpace(taskTitle)
                        ? tasks.FirstOrDefault(t => t.Title.Contains(taskTitle.Trim(), StringComparison.OrdinalIgnoreCase))
                        : null);

                if (matched is null)
                    return new McpToolExecutionResult(true, false, false, string.Empty, "Matching task was not found.");

                if (taskId is > 0 && !string.IsNullOrWhiteSpace(taskTitle) &&
                    !matched.Title.Contains(taskTitle.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return new McpToolExecutionResult(true, false, false, string.Empty, "Task ID and task_title do not match.");
                }

                var scope = await _scopeEnforcer.EnforceAgentToolAsync(0, authContext.AgentName, "update_task", matched.Title, null, ct);
                if (!scope.IsAllowed)
                    return new McpToolExecutionResult(false, false, false, scope.BlockedResponse, scope.BlockedResponse, scope.Reason);

                TaskWorkflowStatus? nextStatus = null;
                if (!string.IsNullOrWhiteSpace(statusRaw) &&
                    Enum.TryParse<TaskWorkflowStatus>(statusRaw.Replace(" ", ""), true, out var parsedSt))
                {
                    nextStatus = parsedSt;
                }

                var updated = await _taskStore.UpdateTaskAsync(matched.Id, nextStatus, null, null, null, ct);
                if (updated is null)
                    return new McpToolExecutionResult(true, false, false, string.Empty, "Task update failed.");

                if (_notifier is not null)
                    await _notifier.NotifyTaskUpdatedAsync(updated, ct);

                return new McpToolExecutionResult(
                    true,
                    false,
                    true,
                    JsonSerializer.Serialize(new
                    {
                        updated.Id,
                        updated.Title,
                        status = updated.Status.ToString(),
                        priority = updated.Priority.ToString(),
                        updated.AssigneeId
                    }));
            }

            default:
                return new McpToolExecutionResult(true, false, false, string.Empty, $"Unknown AFISOL Hive MCP tool '{cleanTool}'.");
        }
    }

    private async Task<McpToolExecutionResult> ExecuteSystemToolFromMcpAsync(string toolName, JsonElement arguments, int initiatorUserId, CancellationToken ct)
    {
        switch (toolName.ToLowerInvariant())
        {
            case "create_task":
            {
                var title = ReadStringArg(arguments, "title")?.Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(title))
                    return new McpToolExecutionResult(true, false, false, string.Empty, "Task 'title' argument is required.");
                var prioRaw = ReadStringArg(arguments, "priority");
                var priority = Enum.TryParse<TaskPriority>(prioRaw, true, out var p) ? p : TaskPriority.Normal;
                var created = await _taskStore.CreateTaskAsync(title, priority, null, 2, 3, 8, null, ct);
                return new McpToolExecutionResult(true, false, true, JsonSerializer.Serialize(new { created.Id, created.Title, status = created.Status.ToString() }));
            }
            case "optimize_workload":
            {
                var (_, summary) = await _taskStore.OptimizeWorkloadAsync(ct);
                return new McpToolExecutionResult(true, false, true, summary);
            }
            default:
                return new McpToolExecutionResult(true, false, false, string.Empty, $"Built-in ERP tool '{toolName}' should be invoked via natural chat prompts.");
        }
    }

    private static async Task<(int StatusCode, string? SessionId, string Body)> SendJsonRpcPostAsync(
        HttpClient client,
        Uri uri,
        string jsonBody,
        string? bearerToken,
        string? sessionId,
        CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, uri);
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        if (!string.IsNullOrWhiteSpace(bearerToken))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        if (!string.IsNullOrWhiteSpace(sessionId))
            req.Headers.TryAddWithoutValidation("Mcp-Session-Id", sessionId);
        req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

        using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        var nextSessionId = resp.Headers.TryGetValues("Mcp-Session-Id", out var values) ? values.FirstOrDefault() : sessionId;
        var body = await ReadBoundedBodyAsync(resp.Content, MaxSyncPayloadBytes, ct);
        return ((int)resp.StatusCode, nextSessionId, body);
    }

    private static async Task SendBestEffortNotificationAsync(
        HttpClient client,
        Uri uri,
        string? bearerToken,
        string? sessionId,
        CancellationToken ct)
    {
        try
        {
            var payload = JsonSerializer.Serialize(new { jsonrpc = "2.0", method = "notifications/initialized" });
            using var req = new HttpRequestMessage(HttpMethod.Post, uri);
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
            if (!string.IsNullOrWhiteSpace(bearerToken))
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
            if (!string.IsNullOrWhiteSpace(sessionId))
                req.Headers.TryAddWithoutValidation("Mcp-Session-Id", sessionId);
            req.Content = new StringContent(payload, Encoding.UTF8, "application/json");
            using var _ = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        }
        catch
        {
            // Notifications are best-effort per MCP Streamable HTTP specification.
        }
    }

    private static async Task<string> ReadBoundedBodyAsync(HttpContent content, int maxBytes, CancellationToken ct)
    {
        await using var stream = await content.ReadAsStreamAsync(ct);
        using var ms = new MemoryStream();
        var buffer = new byte[8192];
        int total = 0;
        while (total < maxBytes)
        {
            var toRead = Math.Min(buffer.Length, maxBytes - total);
            var read = await stream.ReadAsync(buffer.AsMemory(0, toRead), ct);
            if (read <= 0) break;
            ms.Write(buffer, 0, read);
            total += read;
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private static bool TryExtractJsonRpcEnvelope(string rawBody, out JsonElement root)
    {
        root = default;
        if (string.IsNullOrWhiteSpace(rawBody)) return false;

        var trimmed = rawBody.Trim();
        if (trimmed.StartsWith('{'))
        {
            try
            {
                using var doc = JsonDocument.Parse(trimmed);
                if (doc.RootElement.ValueKind == JsonValueKind.Object)
                {
                    root = doc.RootElement.Clone();
                    return true;
                }
            }
            catch (JsonException) { }
        }

        // Parse text/event-stream "data: {...}" frames, preferring the last valid JSON-RPC response frame.
        JsonElement? lastValid = null;
        var lines = rawBody.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
        var dataSb = new StringBuilder();
        foreach (var line in lines)
        {
            if (line.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                if (dataSb.Length > 0) dataSb.Append('\n');
                dataSb.Append(line[5..].TrimStart());
            }
            else if (string.IsNullOrWhiteSpace(line) && dataSb.Length > 0)
            {
                TryCaptureEventFrame(dataSb.ToString(), ref lastValid);
                dataSb.Clear();
            }
        }
        if (dataSb.Length > 0)
            TryCaptureEventFrame(dataSb.ToString(), ref lastValid);

        if (lastValid.HasValue)
        {
            root = lastValid.Value;
            return true;
        }
        return false;
    }

    private static void TryCaptureEventFrame(string candidate, ref JsonElement? target)
    {
        var trimmed = candidate.Trim();
        if (string.IsNullOrWhiteSpace(trimmed) || !trimmed.StartsWith('{')) return;
        try
        {
            using var doc = JsonDocument.Parse(trimmed);
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                (doc.RootElement.TryGetProperty("result", out _) || doc.RootElement.TryGetProperty("error", out _)))
            {
                target = doc.RootElement.Clone();
            }
        }
        catch (JsonException) { }
    }

    private static bool TryExtractToolsArray(string rawBody, out List<JsonElement> tools)
    {
        tools = new List<JsonElement>();
        if (!TryExtractJsonRpcEnvelope(rawBody, out var envelope)) return false;
        if (!envelope.TryGetProperty("result", out var result) || result.ValueKind != JsonValueKind.Object) return false;
        if (!result.TryGetProperty("tools", out var toolsProp) || toolsProp.ValueKind != JsonValueKind.Array) return false;

        foreach (var item in toolsProp.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Object)
                tools.Add(item.Clone());
        }
        return true;
    }

    private static (bool IsError, string OutputText) ExtractToolCallOutput(string rawBody)
    {
        if (!TryExtractJsonRpcEnvelope(rawBody, out var envelope))
            return (false, CapOutput(rawBody));

        if (envelope.TryGetProperty("error", out var rpcErr) && rpcErr.ValueKind == JsonValueKind.Object)
        {
            var errMsg = ReadStringArg(rpcErr, "message") ?? rpcErr.GetRawText();
            return (true, CapOutput(errMsg));
        }

        if (envelope.TryGetProperty("result", out var result) && result.ValueKind == JsonValueKind.Object)
        {
            var isErr = result.TryGetProperty("isError", out var isErrProp) && isErrProp.ValueKind == JsonValueKind.True;
            if (result.TryGetProperty("content", out var contentProp) && contentProp.ValueKind == JsonValueKind.Array)
            {
                var sb = new StringBuilder();
                foreach (var block in contentProp.EnumerateArray())
                {
                    if (block.ValueKind == JsonValueKind.Object &&
                        block.TryGetProperty("text", out var textProp) &&
                        textProp.ValueKind == JsonValueKind.String)
                    {
                        if (sb.Length > 0) sb.AppendLine();
                        sb.Append(textProp.GetString());
                    }
                    else
                    {
                        if (sb.Length > 0) sb.AppendLine();
                        sb.Append(block.GetRawText());
                    }
                }
                return (isErr, CapOutput(sb.ToString()));
            }
            return (isErr, CapOutput(result.GetRawText()));
        }

        return (false, CapOutput(rawBody));
    }

    private static string CapOutput(string text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        return text.Length > MaxToolOutputChars ? text[..MaxToolOutputChars] + "\n...[truncated at 64 KB]" : text;
    }

    private static string WrapUntrustedOutput(string toolName, string text)
    {
        var safeText = (text ?? string.Empty).Replace("</untrusted_mcp_output>", "&lt;/untrusted_mcp_output&gt;", StringComparison.OrdinalIgnoreCase);
        return $"<untrusted_mcp_output tool=\"{toolName}\">\n{safeText}\n</untrusted_mcp_output>";
    }

    private static string? ReadStringArg(JsonElement obj, string propertyName)
    {
        if (obj.ValueKind != JsonValueKind.Object) return null;
        if (!obj.TryGetProperty(propertyName, out var prop)) return null;
        return prop.ValueKind == JsonValueKind.String ? prop.GetString() : prop.ToString();
    }
}
