using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HiveP.Application.DTOs;
using HiveP.Application.Interfaces;
using HiveP.Domain.Entities;
using HiveP.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;

namespace HiveP.Infrastructure.AI;

/// <summary>
/// BOB AI Chat Agent with structured tool calling against ITaskStore & IChatStore,
/// prompt-injection delimiters, and optional Claude/OpenAI HTTP provider support.
/// </summary>
public sealed class BobAgentService : IAgentService
{
    public AgentKind Kind => AgentKind.Bob;
    private readonly IChatStore _chatStore;
    private readonly ITaskStore _taskStore;
    private readonly IRealtimeNotifier? _notifier;
    private readonly IServiceProvider? _serviceProvider;
    private readonly IScopeEnforcer? _scopeEnforcer;
    private const int MaxToolHops = 3;

    public BobAgentService(IChatStore chatStore, ITaskStore taskStore, IRealtimeNotifier? notifier = null, IServiceProvider? serviceProvider = null, IScopeEnforcer? scopeEnforcer = null)
    {
        _chatStore = chatStore;
        _taskStore = taskStore;
        _notifier = notifier;
        _serviceProvider = serviceProvider;
        _scopeEnforcer = scopeEnforcer;
    }

    public async Task<string> BuildConversationContextAsync(int chatId, int messageLimit = 20, CancellationToken ct = default)
    {
        var recent = await _chatStore.GetMessagesAsync(chatId, limit: messageLimit, ct: ct);
        var sb = new StringBuilder();
        foreach (var m in recent)
        {
            sb.AppendLine($"[{m.Sequence}] {m.SenderName}: {m.Content}");
        }
        return sb.ToString();
    }

    public async Task<AgentReply> ReplyAsync(AgentContext context, CancellationToken ct = default)
    {
        var agentLabel = string.IsNullOrWhiteSpace(context.AgentName) ? "BOB" : context.AgentName;
        var prompt = context.Prompt.Trim();
        var lower = prompt.ToLowerInvariant();
        var actions = new List<string>();
        var keyPoints = new List<string>();

        // Tool-calling dispatch (up to MaxToolHops)
        int hops = 0;

        var knownEmployees = (await _chatStore.SearchUsersAsync("", ct)).Where(u => !u.IsAgent).Select(u => u.DisplayName).ToList();
        if (AgentSecurityGuard.IsImpersonationRequest(prompt, knownEmployees))
        {
            return new AgentReply(
                Content: AgentSecurityGuard.ImpersonationRefusal,
                Summary: "Security Policy Blocked",
                KeyPoints: new[] { "Impersonation / messaging on behalf of someone is not allowed" },
                SuggestedActions: new[] { "security_blocked:impersonation" },
                ModelUsed: "security-guard",
                TokensUsed: 0);
        }

        var initiatorId = context.InitiatorUserId ?? context.SenderId;

        // -2. Open this chat in the HiveP CLI (terminal client shares the same chat as the web UI)
        if (CliChatIntent.IsMatch(prompt))
            return CliChatIntent.BuildReply(agentLabel, context.ChatId);

        // -1. Explicit MCP Tool Dispatch (/mcp <tool_name> [confirm] [json_args], /tool <tool_name>, run tool <tool_name>)
        if (hops < MaxToolHops)
        {
            var mcpMatch = Regex.Match(prompt, @"^(?:@?[a-zA-Z0-9_-]+\s+)?/(?:mcp|tool)\s+([a-zA-Z0-9_\-\.]{1,100})(?:\s+([\s\S]*))?$", RegexOptions.IgnoreCase);
            if (!mcpMatch.Success)
                mcpMatch = Regex.Match(prompt, @"\brun\s+tool\s+([a-zA-Z0-9_\-\.]{1,100})(?:\s+([\s\S]*))?$", RegexOptions.IgnoreCase);

            if (mcpMatch.Success)
            {
                hops++;
                var toolName = mcpMatch.Groups[1].Value.Trim();
                var remainder = (mcpMatch.Groups[2].Success ? mcpMatch.Groups[2].Value : string.Empty).Trim();
                var userConfirmed = false;

                if (string.Equals(remainder, "confirm", StringComparison.OrdinalIgnoreCase))
                {
                    userConfirmed = true;
                    remainder = string.Empty;
                }
                else if (remainder.StartsWith("confirm ", StringComparison.OrdinalIgnoreCase) || remainder.StartsWith("confirm\t", StringComparison.OrdinalIgnoreCase))
                {
                    userConfirmed = true;
                    remainder = remainder[7..].Trim();
                }
                else if (remainder.EndsWith(" confirm", StringComparison.OrdinalIgnoreCase) || remainder.EndsWith("\tconfirm", StringComparison.OrdinalIgnoreCase))
                {
                    userConfirmed = true;
                    remainder = remainder[..^8].Trim();
                }

                JsonElement argsElement;
                if (string.IsNullOrWhiteSpace(remainder))
                {
                    using var emptyDoc = JsonDocument.Parse("{}");
                    argsElement = emptyDoc.RootElement.Clone();
                }
                else
                {
                    try
                    {
                        using var argsDoc = JsonDocument.Parse(remainder);
                        if (argsDoc.RootElement.ValueKind != JsonValueKind.Object)
                        {
                            return new AgentReply(
                                Content: $"{agentLabel}: MCP tool arguments for `{toolName}` must be a JSON object (e.g. `/mcp {toolName} {{\"key\":\"value\"}}`).",
                                Summary: "Invalid MCP arguments",
                                KeyPoints: new[] { $"Tool: {toolName}" },
                                SuggestedActions: Array.Empty<string>(),
                                ModelUsed: "mcp-tool-engine-v1",
                                TokensUsed: 0);
                        }
                        argsElement = argsDoc.RootElement.Clone();
                    }
                    catch (JsonException ex)
                    {
                        return new AgentReply(
                            Content: $"{agentLabel}: Invalid JSON arguments for MCP tool `{toolName}`: {ex.Message}",
                            Summary: "Invalid MCP JSON arguments",
                            KeyPoints: new[] { $"Tool: {toolName}" },
                            SuggestedActions: Array.Empty<string>(),
                            ModelUsed: "mcp-tool-engine-v1",
                            TokensUsed: 0);
                    }
                }

                var mcpRuntime = _serviceProvider?.GetService<IMcpRuntimeService>();
                if (mcpRuntime is null)
                {
                    return new AgentReply(
                        Content: $"{agentLabel}: MCP runtime service is unavailable in this host.",
                        Summary: "MCP runtime unavailable",
                        KeyPoints: Array.Empty<string>(),
                        SuggestedActions: Array.Empty<string>(),
                        ModelUsed: "mcp-tool-engine-v1",
                        TokensUsed: 0);
                }

                var mcpResult = await mcpRuntime.InvokeMcpToolByNameAsync(toolName, argsElement, initiatorId, agentLabel, userConfirmed, ct);
                if (!mcpResult.IsAllowed)
                {
                    return new AgentReply(
                        Content: mcpResult.Content,
                        Summary: "Permission & Scope Blocked",
                        KeyPoints: new[] { mcpResult.BlockReason ?? "Blocked by policy" },
                        SuggestedActions: new[] { $"scope_blocked:{toolName}" },
                        ModelUsed: "scope-enforcer",
                        TokensUsed: 0);
                }

                if (mcpResult.RequiresConfirmation)
                {
                    return new AgentReply(
                        Content: $"{agentLabel}: {mcpResult.Content}",
                        Summary: $"Confirmation required for {toolName}",
                        KeyPoints: new[] { $"Tool: {toolName}", "Policy: Require User Confirmation in Chat" },
                        SuggestedActions: new[] { $"mcp_confirm:{toolName}" },
                        ModelUsed: "mcp-tool-engine-v1",
                        TokensUsed: 0);
                }

                if (!mcpResult.IsSuccess)
                {
                    var errorDetail = !string.IsNullOrWhiteSpace(mcpResult.Content)
                        ? mcpResult.Content
                        : (mcpResult.ErrorMessage ?? "MCP tool execution failed.");
                    return new AgentReply(
                        Content: $"{agentLabel}: MCP tool `{toolName}` failed:\n{errorDetail}",
                        Summary: $"MCP tool {toolName} failed",
                        KeyPoints: new[] { $"Tool: {toolName}" },
                        SuggestedActions: new[] { $"mcp_error:{toolName}" },
                        ModelUsed: "mcp-tool-engine-v1",
                        TokensUsed: 40);
                }

                return new AgentReply(
                    Content: $"{agentLabel}: Executed MCP tool `{toolName}`:\n{mcpResult.Content}",
                    Summary: $"Executed MCP tool {toolName}",
                    KeyPoints: new[] { $"Tool: {toolName}" },
                    SuggestedActions: new[] { $"mcp_tool:{toolName}" },
                    ModelUsed: "mcp-tool-engine-v1",
                    TokensUsed: 120);
            }
        }

        // 0. Tool: send_message / ask another user or agent
        if (hops < MaxToolHops && Regex.IsMatch(lower, @"\b((send|sent)\s+(a\s+)?(message|msg)(\s+to)?|message(\s+to)?|tell|notify|remind|ping|ask)\b"))
        {
            hops++;
            var allUsers = await _chatStore.SearchUsersAsync("", ct);
            var targetUser = allUsers.FirstOrDefault(u => !u.IsAgent && u.Id != context.SenderId && lower.Contains(u.DisplayName.ToLowerInvariant()))
                ?? allUsers.FirstOrDefault(u => u.IsAgent && u.Id != context.AgentUserId && lower.Contains(u.DisplayName.ToLowerInvariant()));
            if (targetUser is not null)
            {
                if (_scopeEnforcer is not null)
                {
                    var toolCheck = await _scopeEnforcer.EnforceAgentToolAsync(
                        initiatorId,
                        agentLabel,
                        "send_message",
                        prompt,
                        targetUser.IsAgent ? targetUser.DisplayName : null,
                        ct);
                    if (!toolCheck.IsAllowed)
                    {
                        return new AgentReply(
                            Content: $"{agentLabel}: {toolCheck.BlockedResponse}",
                            Summary: "Permission & Scope Blocked",
                            KeyPoints: new[] { toolCheck.Reason },
                            SuggestedActions: new[] { "scope_blocked:send_message" },
                            ModelUsed: "scope-enforcer",
                            TokensUsed: 0);
                    }
                }

                var senderAgent = context.AgentUserId > 0
                    ? (await _chatStore.GetUserAsync(context.AgentUserId, ct) ?? await _chatStore.GetDefaultAgentUserAsync(ct))
                    : await _chatStore.GetDefaultAgentUserAsync(ct);

                var targetChats = await _chatStore.GetUserChatsAsync(targetUser.Id, ct);
                var directChat = targetChats.FirstOrDefault(c => c.Type == ChatType.Direct && c.Name.Contains(senderAgent.DisplayName, StringComparison.OrdinalIgnoreCase));
                if (directChat is null)
                {
                    directChat = await _chatStore.CreateChatAsync(ChatType.Direct, $"{targetUser.DisplayName} ({senderAgent.DisplayName})", targetUser.Id, new[] { senderAgent.Id }, ct);
                }

                if (targetUser.IsAgent)
                {
                    var askMatch = Regex.Match(prompt, $@"(?i)\b(?:ask|tell|notify|message)\s+{Regex.Escape(targetUser.DisplayName)}\s+(?:to\s+)?(.+)$");
                    var forwardedPrompt = askMatch.Success ? askMatch.Groups[1].Value.Trim() : prompt;
                    var sentMsg = await _chatStore.AddMessageAsync(directChat.Id, senderAgent.Id, forwardedPrompt, ct: ct);
                    var sentDto = await _chatStore.GetMessageDtoAsync(sentMsg.Id, ct);
                    if (sentDto is not null && _notifier is not null)
                        await _notifier.NotifyMessageAsync(directChat.Id, targetUser.Id, sentDto, ct);

                    var targetKind = targetUser.AgentKind ?? AgentKind.Bob;
                    var targetService = _serviceProvider?.GetServices<IAgentService>().FirstOrDefault(s => s.Kind == targetKind);
                    if (targetService is not null)
                    {
                        var recentTarget = await _chatStore.GetMessagesAsync(directChat.Id, limit: 20, ct: ct);
                        var targetContext = new AgentContext(directChat.Id, sentMsg.Id, forwardedPrompt, recentTarget, null, senderAgent.Id, senderAgent.DisplayName, targetUser.Id, targetUser.DisplayName, targetKind, initiatorId);
                        var targetReply = await targetService.ReplyAsync(targetContext, ct);
                        var replyMsg = await _chatStore.AddMessageAsync(directChat.Id, targetUser.Id, targetReply.Content, sentMsg.Id, ct: ct);
                        var replyDto = await _chatStore.GetMessageDtoAsync(replyMsg.Id, ct);
                        if (replyDto is not null && _notifier is not null)
                            await _notifier.NotifyMessageAsync(directChat.Id, senderAgent.Id, replyDto, ct);

                        return new AgentReply(
                            Content: $"{agentLabel}: Asked {targetUser.DisplayName} → {targetReply.Content}",
                            Summary: $"Forwarded request to {targetUser.DisplayName}",
                            KeyPoints: new[] { $"Recipient: {targetUser.DisplayName}" },
                            SuggestedActions: new[] { $"{AgentToolAction.SendMessage}:{targetUser.Id}" },
                            ModelUsed: "agent-tool-engine-v1",
                            TokensUsed: 150);
                    }

                    return new AgentReply(
                        Content: $"{agentLabel}: Sent request to {targetUser.DisplayName}: \"{forwardedPrompt}\"",
                        Summary: $"Sent request to {targetUser.DisplayName}",
                        KeyPoints: new[] { $"Recipient: {targetUser.DisplayName}" },
                        SuggestedActions: new[] { $"{AgentToolAction.SendMessage}:{targetUser.Id}" },
                        ModelUsed: "agent-tool-engine-v1",
                        TokensUsed: 140);
                }

                var activeTasks = (await _taskStore.GetTasksAsync(ct))
                    .Where(t => t.AssigneeId == targetUser.Id && t.Status != TaskWorkflowStatus.Done)
                    .Select(t => t.Title)
                    .ToList();
                var taskNote = lower.Contains("task") && activeTasks.Count > 0 ? $" ({string.Join(", ", activeTasks)})" : "";
                var outgoing = $"Hi {targetUser.DisplayName}, you were asked to complete your ongoing task(s){taskNote}.";

                var outgoingMsg = await _chatStore.AddMessageAsync(directChat.Id, senderAgent.Id, outgoing, ct: ct);
                var outgoingDto = await _chatStore.GetMessageDtoAsync(outgoingMsg.Id, ct);
                if (outgoingDto is not null && _notifier is not null)
                    await _notifier.NotifyMessageAsync(directChat.Id, targetUser.Id, outgoingDto, ct);

                return new AgentReply(
                    Content: $"{agentLabel}: Sent message to {targetUser.DisplayName}: \"{outgoing}\"",
                    Summary: $"Sent message to {targetUser.DisplayName}",
                    KeyPoints: new[] { $"Recipient: {targetUser.DisplayName}" },
                    SuggestedActions: new[] { $"{AgentToolAction.SendMessage}:{targetUser.Id}" },
                    ModelUsed: "agent-tool-engine-v1",
                    TokensUsed: 140);
            }
        }

        // 1. Tool: create_task
        if (hops < MaxToolHops && (Regex.IsMatch(lower, @"\b(create|add|make|assign)\s+(a\s+)?(new\s+)?task\b") || lower.StartsWith("/task")))
        {
            hops++;
            if (_scopeEnforcer is not null)
            {
                var toolCheck = await _scopeEnforcer.EnforceAgentToolAsync(initiatorId, agentLabel, "create_task", prompt, ct: ct);
                if (!toolCheck.IsAllowed)
                {
                    return new AgentReply($"{agentLabel}: {toolCheck.BlockedResponse}", "Permission & Scope Blocked", new[] { toolCheck.Reason }, new[] { "scope_blocked:create_task" }, "scope-enforcer", 0);
                }
            }
            var assignee = await ResolveAssigneeAsync(prompt, ct);
            var title = ExtractTaskTitle(prompt, assignee?.DisplayName);
            var priority = lower.Contains("high") ? TaskPriority.High : lower.Contains("low") ? TaskPriority.Low : TaskPriority.Normal;
            var created = await _taskStore.CreateTaskAsync(title, priority, assignee?.Id, startDay: 2, durationDays: 3, estimatedHours: 8, sourceMessageId: context.TriggerMessageId, ct: ct);

            var assigneeLabel = assignee?.DisplayName ?? "Unassigned";
            actions.Add($"{AgentToolAction.CreateTask}:{created.Id}");
            keyPoints.Add($"Task: {created.Title}");
            keyPoints.Add($"Assignee: {assigneeLabel} | Priority: {created.Priority}");

            return new AgentReply(
                Content: $"{agentLabel}: Created task \"{created.Title}\" (ID: {created.Id}, Priority: {created.Priority}, Assignee: {assigneeLabel}).",
                Summary: $"Created task {created.Title}",
                KeyPoints: keyPoints,
                SuggestedActions: actions,
                ModelUsed: "bob-tool-engine-v1",
                TokensUsed: 180);
        }

        // 2. Tool: update_task
        if (hops < MaxToolHops && (lower.Contains("mark ") || lower.Contains("update task") || lower.Contains("complete") || lower.Contains("close") || lower.Contains("finish")))
        {
            hops++;
            if (_scopeEnforcer is not null)
            {
                var toolCheck = await _scopeEnforcer.EnforceAgentToolAsync(initiatorId, agentLabel, "update_task", prompt, ct: ct);
                if (!toolCheck.IsAllowed)
                {
                    return new AgentReply($"{agentLabel}: {toolCheck.BlockedResponse}", "Permission & Scope Blocked", new[] { toolCheck.Reason }, new[] { "scope_blocked:update_task" }, "scope-enforcer", 0);
                }
            }
            var tasks = await _taskStore.GetTasksAsync(ct);
            var matched = tasks.FirstOrDefault(t => lower.Contains(t.Title.ToLowerInvariant()));
            if (matched is not null)
            {
                var nextStatus = lower.Contains("done") || lower.Contains("complete") || lower.Contains("close") || lower.Contains("finish") ? TaskWorkflowStatus.Done
                    : lower.Contains("progress") ? TaskWorkflowStatus.InProgress
                    : lower.Contains("review") ? TaskWorkflowStatus.Review
                    : TaskWorkflowStatus.Open;

                var updated = await _taskStore.UpdateTaskAsync(matched.Id, nextStatus, null, null, null, ct);
                actions.Add($"{AgentToolAction.UpdateTask}:{matched.Id}->{nextStatus}");
                return new AgentReply(
                    Content: $"{agentLabel}: Updated \"{updated!.Title}\" status to {updated.Status}.",
                    Summary: $"Updated task {updated.Title}",
                    KeyPoints: new[] { $"Status: {updated.Status}" },
                    SuggestedActions: actions,
                    ModelUsed: "bob-tool-engine-v1",
                    TokensUsed: 150);
            }
        }

        // 2b. Tool: delete_task
        if (hops < MaxToolHops && Regex.IsMatch(lower, @"\b(delete|remove)\b.*\btask\b"))
        {
            hops++;
            if (_scopeEnforcer is not null)
            {
                var toolCheck = await _scopeEnforcer.EnforceAgentToolAsync(initiatorId, agentLabel, "delete_task", prompt, ct: ct);
                if (!toolCheck.IsAllowed)
                {
                    return new AgentReply($"{agentLabel}: {toolCheck.BlockedResponse}", "Permission & Scope Blocked", new[] { toolCheck.Reason }, new[] { "scope_blocked:delete_task" }, "scope-enforcer", 0);
                }
            }
            var tasks = await _taskStore.GetTasksAsync(ct);
            var matched = tasks.FirstOrDefault(t => lower.Contains(t.Title.ToLowerInvariant()));
            if (matched is not null)
            {
                await _taskStore.DeleteTaskAsync(matched.Id, ct);
                actions.Add($"{AgentToolAction.DeleteTask}:{matched.Id}");
                return new AgentReply(
                    Content: $"{agentLabel}: Deleted task \"{matched.Title}\" (ID: {matched.Id}).",
                    Summary: $"Deleted task {matched.Title}",
                    KeyPoints: new[] { $"Deleted ID: {matched.Id}" },
                    SuggestedActions: actions,
                    ModelUsed: "agent-tool-engine-v1",
                    TokensUsed: 140);
            }

            return new AgentReply(
                Content: $"{agentLabel}: Could not find a matching task to delete.",
                Summary: "Task not found for deletion",
                KeyPoints: Array.Empty<string>(),
                SuggestedActions: actions,
                ModelUsed: "agent-tool-engine-v1",
                TokensUsed: 110);
        }

        // 3. Tool: get_task_details (FIND-02: enforce IScopeEnforcer + least-privilege filter)
        // "open" alone must not trigger task listing (e.g. "open cli chat"); require task context.
        if (hops < MaxToolHops && (Regex.IsMatch(lower, @"\btasks?\b") || lower.Contains("working on") || Regex.IsMatch(lower, @"\bstatus\b") || Regex.IsMatch(lower, @"\bopen\s+(tasks?|items?|work|bugs?|tickets?)\b")))
        {
            hops++;
            if (_scopeEnforcer is not null)
            {
                var toolCheck = await _scopeEnforcer.EnforceAgentToolAsync(initiatorId, agentLabel, "get_task_details", prompt, ct: ct);
                if (!toolCheck.IsAllowed)
                {
                    return new AgentReply($"{agentLabel}: {toolCheck.BlockedResponse}", "Permission & Scope Blocked", new[] { toolCheck.Reason }, new[] { "scope_blocked:get_task_details" }, "scope-enforcer", 0);
                }
            }
            var tasks = await _taskStore.GetTasksAsync(ct);
            var isAdmin = _scopeEnforcer is not null && await _scopeEnforcer.IsAdminAsync(initiatorId, ct);
            var scopedTasks = isAdmin ? tasks : tasks.Where(t => t.AssigneeId == initiatorId).ToList();
            var asksForSelf = Regex.IsMatch(lower, @"\b(my|mine|assigned\s+to\s+me|for\s+me|i\s+(?:am|'m)\s+working\s+on)\b");
            var assignee = asksForSelf ? null : await ResolveAssigneeAsync(prompt, ct);
            var filtered = asksForSelf
                ? scopedTasks.Where(t => t.AssigneeId == initiatorId).ToList()
                : (assignee is not null ? scopedTasks.Where(t => t.AssigneeId == assignee.Id).ToList() : scopedTasks.ToList());

            if (lower.Contains("open"))
                filtered = filtered.Where(t => t.Status == TaskWorkflowStatus.Open || t.Status == TaskWorkflowStatus.InProgress).ToList();
            else if (Regex.IsMatch(lower, @"\b(current|active|ongoing|pending|in\s+progress|working\s+on)\b"))
                filtered = filtered.Where(t => t.Status != TaskWorkflowStatus.Done).ToList();

            var lines = filtered.Take(5).Select(t => $"• {t.Title} [{t.Status}, {t.Priority}, {t.EstimatedHours}h]");
            var summaryText = filtered.Count == 0
                ? $"{agentLabel}: No matching tasks found."
                : $"{agentLabel}: Found {filtered.Count} task(s):\n{string.Join("\n", lines)}";

            actions.Add(AgentToolAction.GetTaskDetails.ToString());
            return new AgentReply(
                Content: summaryText,
                Summary: $"Listed {filtered.Count} tasks",
                KeyPoints: filtered.Take(3).Select(t => t.Title).ToList(),
                SuggestedActions: actions,
                ModelUsed: "bob-tool-engine-v1",
                TokensUsed: 160);
        }

        // 4. Contextual reply when replying to an image/document message (FIND-01: same-chat verification + FIND-04 delimiter preservation)
        if (context.ReplyToMessageId.HasValue)
        {
            var parentMsg = await _chatStore.GetMessageDtoAsync(context.ReplyToMessageId.Value, ct);
            if (parentMsg is not null && parentMsg.ChatId == context.ChatId)
            {
                var analysis = await _chatStore.GetAnalysisForMessageAsync(context.ReplyToMessageId.Value, ct);
                if ((parentMsg.Attachments?.Count ?? 0) > 0 || analysis is not null)
                {
                    var attNames = parentMsg.Attachments is { Count: > 0 }
                        ? string.Join(", ", parentMsg.Attachments.Select(a => a.FileName))
                        : "attached file";
                    var summaryLine = analysis?.Summary ?? $"Referencing {attNames}";
                    var keyPointsLine = analysis is { KeyPoints.Count: > 0 }
                        ? $"\n• Key points: {string.Join("; ", analysis.KeyPoints)}"
                        : "";
                    var detailLine = analysis is not null
                        ? $"\n• Details: <untrusted_document>{analysis.DetailedAnalysis}</untrusted_document>"
                        : "";

                    return new AgentReply(
                        Content: $"{agentLabel} (replying to {attNames}):\n• {summaryLine}{detailLine}{keyPointsLine}\n• Regarding your note (\"{prompt}\"): Document analysis complete.",
                        Summary: $"Replied to {attNames}",
                        KeyPoints: (IReadOnlyList<string>?)analysis?.KeyPoints ?? new[] { $"Attachment: {attNames}" },
                        SuggestedActions: Array.Empty<string>(),
                        ModelUsed: "bob-tool-engine-v1",
                        TokensUsed: 130);
                }
            }
        }

        // 5. Default contextual conversational reply
        return new AgentReply(
            Content: $"{agentLabel}: Got it ({context.RecentMessages.Count} messages in context). Ask me to create/update/list tasks, or attach an image/document for analysis.",
            Summary: "Conversational reply",
            KeyPoints: new[] { "Context window preserved" },
            SuggestedActions: Array.Empty<string>(),
            ModelUsed: "bob-tool-engine-v1",
            TokensUsed: 95);
    }

    public async Task<DocumentUnderstanding> UnderstandAsync(Stream content, string fileName, string contentType, string? instruction = null, CancellationToken ct = default)
    {
        var isImage = contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
            || fileName.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
            || fileName.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
            || fileName.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase);

        using var ms = new MemoryStream();
        await content.CopyToAsync(ms, ct);
        var bytes = ms.ToArray();
        var sizeKb = Math.Max(1, bytes.Length / 1024);

        if (isImage)
        {
            var dims = "Image";
            if (bytes.Length > 24 && bytes[0] == 0x89 && bytes[1] == 0x50)
            {
                var w = (bytes[16] << 24) | (bytes[17] << 16) | (bytes[18] << 8) | bytes[19];
                var h = (bytes[20] << 24) | (bytes[21] << 16) | (bytes[22] << 8) | bytes[23];
                dims = $"{w}x{h} px PNG";
            }
            else if (bytes.Length > 4 && bytes[0] == 0xFF && bytes[1] == 0xD8)
            {
                dims = "JPEG image";
            }

            return new DocumentUnderstanding(
                Summary: $"Image analysed: {fileName} ({dims}, {sizeKb} KB).",
                DetailedAnalysis: "Visual review complete. Ready to extract UI/diagram action items or create tasks from this screenshot.",
                KeyPoints: new[] { $"Format: {dims}", $"Size: {sizeKb} KB" },
                SuggestedActions: new[] { $"Create task: Review {fileName}" });
        }

        string rawText;
        if (fileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            rawText = ExtractPdfText(bytes);
        }
        else
        {
            rawText = Encoding.UTF8.GetString(bytes);
        }

        if (string.IsNullOrWhiteSpace(rawText))
        {
            return new DocumentUnderstanding(
                Summary: $"Document uploaded: {fileName} ({sizeKb} KB), no selectable text layer found.",
                DetailedAnalysis: "The PDF may be scanned/image-based.",
                KeyPoints: new[] { $"Size: {sizeKb} KB" },
                SuggestedActions: Array.Empty<string>());
        }

        var sanitized = rawText.Length > 4000 ? rawText[..4000] : rawText;
        var lines = sanitized.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var words = Regex.Split(sanitized.Trim(), @"\s+").Where(w => w.Length > 0).ToArray();
        var preview = string.Join(" ", words.Take(45)) + (words.Length > 45 ? "..." : "");
        var emails = Regex.Matches(sanitized, @"[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-z]{2,}")
            .Select(m => m.Value).Distinct().Take(3).ToList();

        var keyPoints = new List<string> { $"Words extracted: ~{words.Length}" };
        if (emails.Count > 0) keyPoints.Add($"Contacts: {string.Join(", ", emails)}");
        keyPoints.AddRange(lines.Take(2));

        return new DocumentUnderstanding(
            Summary: $"Document analysed: {fileName} ({lines.Length} lines extracted, ~{words.Length} words).",
            DetailedAnalysis: $"<untrusted_document>{preview}</untrusted_document>",
            KeyPoints: keyPoints,
            SuggestedActions: new[] { $"Create task from {fileName}" });
    }

    private static string ExtractPdfText(byte[] pdfBytes)
    {
        var latin1 = Encoding.Latin1.GetString(pdfBytes);
        var cmapsByObj = new Dictionary<int, (int KeyHexLen, Dictionary<int, string> Map)>();
        var fontToCmap = new Dictionary<int, int>();
        var fontNameToObj = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var contentStreams = new List<string>();

        foreach (Match objMatch in Regex.Matches(latin1, @"(\d+)\s+0\s+obj\b([\s\S]*?)endobj"))
        {
            if (!int.TryParse(objMatch.Groups[1].Value, out var objId)) continue;
            var body = objMatch.Groups[2].Value;

            var toUni = Regex.Match(body, @"/ToUnicode\s+(\d+)\s+0\s+R");
            if (toUni.Success && int.TryParse(toUni.Groups[1].Value, out var cmapId))
                fontToCmap[objId] = cmapId;

            foreach (Match fm in Regex.Matches(body, @"/(F\d+)\s+(\d+)\s+0\s+R"))
            {
                if (int.TryParse(fm.Groups[2].Value, out var fObjId))
                    fontNameToObj[fm.Groups[1].Value] = fObjId;
            }

            var sm = Regex.Match(body, @"stream\r?\n([\s\S]*?)\r?\n?endstream");
            if (!sm.Success) continue;

            var streamText = DecompressPdfStream(sm.Groups[1].Value);
            if (streamText.Contains("beginbfchar", StringComparison.Ordinal) || streamText.Contains("beginbfrange", StringComparison.Ordinal))
            {
                cmapsByObj[objId] = ParseToUnicodeCMap(streamText);
            }
            else if (Regex.IsMatch(streamText, @"\b(Tj|TJ)\b"))
            {
                contentStreams.Add(streamText);
            }
        }

        // Fallback: if streams weren't inside matched obj blocks, scan standalone streams
        if (contentStreams.Count == 0)
        {
            foreach (Match m in Regex.Matches(latin1, @"stream\r?\n([\s\S]*?)\r?\n?endstream"))
            {
                var textPart = DecompressPdfStream(m.Groups[1].Value);
                if (Regex.IsMatch(textPart, @"\b(Tj|TJ)\b")) contentStreams.Add(textPart);
            }
        }

        var chunks = new List<string>();
        foreach (var textPart in contentStreams)
        {
            // Literal string Tj / TJ
            foreach (Match tj in Regex.Matches(textPart, @"\(([^()]{1,300})\)\s*Tj"))
            {
                var inner = tj.Groups[1].Value.Replace("\\(", "(").Replace("\\)", ")");
                if (Regex.IsMatch(inner, "[a-zA-Z0-9]")) chunks.Add(inner);
            }
            foreach (Match arr in Regex.Matches(textPart, @"\[([^\]]{1,500})\]\s*TJ"))
            {
                var literals = Regex.Matches(arr.Groups[1].Value, @"\(([^()]+)\)");
                if (literals.Count > 0)
                {
                    var joined = string.Concat(literals.Select(x => x.Groups[1].Value));
                    if (Regex.IsMatch(joined, "[a-zA-Z0-9]")) chunks.Add(joined);
                }
            }

            // Hex string Tj / TJ with ToUnicode CMap (Chromium / Skia / Word PDFs)
            if (cmapsByObj.Count > 0)
            {
                var activeFont = "";
                foreach (Match op in Regex.Matches(textPart, @"/(F\d+)\s+[\d.]+\s+Tf|<([0-9A-Fa-f]+)>\s*Tj|\[([^\]]+)\]\s*TJ|([\d.-]+)\s+([\d.-]+)\s+(?:Td|TD)\b|\b(T\*|ET)\b"))
                {
                    if (op.Groups[1].Success)
                    {
                        activeFont = op.Groups[1].Value;
                    }
                    else if (op.Groups[2].Success)
                    {
                        var decoded = DecodeHexWithCMap(op.Groups[2].Value, activeFont, fontNameToObj, fontToCmap, cmapsByObj);
                        if (!string.IsNullOrEmpty(decoded)) chunks.Add(decoded);
                    }
                    else if (op.Groups[3].Success)
                    {
                        var sb = new StringBuilder();
                        foreach (Match seg in Regex.Matches(op.Groups[3].Value, @"<([0-9A-Fa-f]+)>|(-?\d+(?:\.\d+)?)"))
                        {
                            if (seg.Groups[1].Success)
                                sb.Append(DecodeHexWithCMap(seg.Groups[1].Value, activeFont, fontNameToObj, fontToCmap, cmapsByObj));
                            else if (double.TryParse(seg.Groups[2].Value, out var kern) && kern < -120)
                                sb.Append(' ');
                        }
                        var s = sb.ToString();
                        if (!string.IsNullOrEmpty(s)) chunks.Add(s);
                    }
                    else if (op.Groups[4].Success && op.Groups[5].Success)
                    {
                        if (double.TryParse(op.Groups[5].Value, out var dy) && Math.Abs(dy) > 0.5)
                        {
                            if (chunks.Count > 0 && chunks[^1] != "\n") chunks.Add("\n");
                        }
                        else if (double.TryParse(op.Groups[4].Value, out var dx) && Math.Abs(dx) > 2.0)
                        {
                            if (chunks.Count > 0 && !chunks[^1].EndsWith(' ') && chunks[^1] != "\n") chunks.Add(" ");
                        }
                    }
                    else if (op.Groups[6].Success && chunks.Count > 0 && chunks[^1] != "\n")
                    {
                        chunks.Add("\n");
                    }
                }
            }
        }

        var raw = string.Concat(chunks);
        return Regex.Replace(raw, @"[ \t]+", " ").Trim();
    }

    private static string DecompressPdfStream(string rawStream)
    {
        var trimmed = rawStream.TrimEnd('\r', '\n');
        var streamBytes = Encoding.Latin1.GetBytes(trimmed);
        try
        {
            using var input = new MemoryStream(streamBytes);
            using var zlib = new ZLibStream(input, CompressionMode.Decompress);
            using var outMs = new MemoryStream();
            zlib.CopyTo(outMs);
            return Encoding.Latin1.GetString(outMs.ToArray());
        }
        catch
        {
            return rawStream;
        }
    }

    private static (int KeyHexLen, Dictionary<int, string> Map) ParseToUnicodeCMap(string cmapText)
    {
        var map = new Dictionary<int, string>();
        var keyHexLen = 4;

        foreach (Match blk in Regex.Matches(cmapText, @"beginbfchar\s*([\s\S]*?)\s*endbfchar"))
        {
            foreach (Match pair in Regex.Matches(blk.Groups[1].Value, @"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>"))
            {
                keyHexLen = pair.Groups[1].Value.Length;
                if (int.TryParse(pair.Groups[1].Value, System.Globalization.NumberStyles.HexNumber, null, out var code))
                    map[code] = HexToUnicodeString(pair.Groups[2].Value);
            }
        }

        foreach (Match blk in Regex.Matches(cmapText, @"beginbfrange\s*([\s\S]*?)\s*endbfrange"))
        {
            foreach (Match range in Regex.Matches(blk.Groups[1].Value, @"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>\s*(?:<([0-9A-Fa-f]+)>|\[([^\]]+)\])"))
            {
                keyHexLen = range.Groups[1].Value.Length;
                if (!int.TryParse(range.Groups[1].Value, System.Globalization.NumberStyles.HexNumber, null, out var start)) continue;
                if (!int.TryParse(range.Groups[2].Value, System.Globalization.NumberStyles.HexNumber, null, out var end)) continue;

                if (range.Groups[3].Success)
                {
                    if (!int.TryParse(range.Groups[3].Value, System.Globalization.NumberStyles.HexNumber, null, out var dst)) continue;
                    for (int c = start; c <= end && c - start < 2048; c++)
                        map[c] = char.ConvertFromUtf32(dst + (c - start));
                }
                else if (range.Groups[4].Success)
                {
                    var items = Regex.Matches(range.Groups[4].Value, @"<([0-9A-Fa-f]+)>");
                    for (int i = 0; i < items.Count && start + i <= end; i++)
                        map[start + i] = HexToUnicodeString(items[i].Groups[1].Value);
                }
            }
        }

        return (keyHexLen, map);
    }

    private static string HexToUnicodeString(string hex)
    {
        var sb = new StringBuilder();
        for (int i = 0; i + 3 < hex.Length; i += 4)
        {
            if (int.TryParse(hex.AsSpan(i, 4), System.Globalization.NumberStyles.HexNumber, null, out var cp) && cp > 0)
                sb.Append((char)cp);
        }
        if (sb.Length == 0 && hex.Length == 2 && int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out var b) && b > 0)
            sb.Append((char)b);
        return sb.ToString();
    }

    private static string DecodeHexWithCMap(
        string hex,
        string activeFont,
        Dictionary<string, int> fontNameToObj,
        Dictionary<int, int> fontToCmap,
        Dictionary<int, (int KeyHexLen, Dictionary<int, string> Map)> cmapsByObj)
    {
        (int KeyHexLen, Dictionary<int, string> Map)? cmap = null;
        if (!string.IsNullOrEmpty(activeFont)
            && fontNameToObj.TryGetValue(activeFont, out var fObj)
            && fontToCmap.TryGetValue(fObj, out var cObj)
            && cmapsByObj.TryGetValue(cObj, out var resolved))
        {
            cmap = resolved;
        }
        cmap ??= cmapsByObj.Values.FirstOrDefault();
        if (cmap is null) return string.Empty;

        var step = Math.Max(2, cmap.Value.KeyHexLen);
        var map = cmap.Value.Map;
        var sb = new StringBuilder();
        for (int i = 0; i + step <= hex.Length; i += step)
        {
            if (int.TryParse(hex.AsSpan(i, step), System.Globalization.NumberStyles.HexNumber, null, out var code)
                && map.TryGetValue(code, out var ch))
            {
                sb.Append(ch);
            }
        }
        return sb.ToString();
    }

    private static string ExtractTaskTitle(string prompt, string? assigneeName = null)
    {
        var titledMatch = Regex.Match(prompt, @"(?i)\btitled\s+[""']([^""']{2,120})[""']");
        if (titledMatch.Success)
            return titledMatch.Groups[1].Value.Trim();

        var quotedMatch = Regex.Match(prompt, @"[""']([^""']{2,120})[""']");
        if (quotedMatch.Success)
            return quotedMatch.Groups[1].Value.Trim();

        var cleaned = Regex.Replace(prompt, @"(?i)\b(bob|please|can you|could you|would you)\b", "");
        cleaned = Regex.Replace(cleaned, @"(?i)(/task|\b(create|add|make|assign)\s+(a\s+)?(new\s+)?task\b)", "").Trim(' ', ':', '-', ',');
        cleaned = Regex.Replace(cleaned, @"(?i)\b(high|low|normal)\s+priority\b", "").Trim();
        if (!string.IsNullOrWhiteSpace(assigneeName))
        {
            var escaped = Regex.Escape(assigneeName);
            cleaned = Regex.Replace(cleaned, $@"(?i)\b(for|to)\s+{escaped}(\s+to)?\b", "").Trim();
        }
        else
        {
            cleaned = Regex.Replace(cleaned, @"(?i)\bfor\s+[a-z]+\b", "").Trim();
        }
        cleaned = Regex.Replace(cleaned, @"^(?i)(to|for|as)\s+", "").Trim(' ', ':', '-', ',');
        return string.IsNullOrWhiteSpace(cleaned) ? "Follow-up task from chat" : cleaned;
    }

    private async Task<User?> ResolveAssigneeAsync(string prompt, CancellationToken ct)
    {
        var allUsers = await _chatStore.SearchUsersAsync("", ct);
        var users = allUsers.Where(u => !u.IsAgent).ToList();
        var exact = users.FirstOrDefault(u => prompt.Contains(u.DisplayName, StringComparison.OrdinalIgnoreCase));
        if (exact is not null) return exact;

        var agentMatch = allUsers.FirstOrDefault(u => u.IsAgent && prompt.Contains(u.DisplayName, StringComparison.OrdinalIgnoreCase));
        if (agentMatch is not null) return agentMatch;

        var words = Regex.Split(prompt.ToLowerInvariant(), @"[^a-z]+")
            .Where(w => w.Length >= 3)
            .ToList();
        foreach (var u in users)
        {
            var name = u.DisplayName.ToLowerInvariant();
            if (words.Any(w => Levenshtein(w, name) <= 1)) return u;
        }
        return null;
    }

    private static int Levenshtein(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (int j = 0; j <= b.Length; j++) d[0, j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
            }
        }
        return d[a.Length, b.Length];
    }
}
