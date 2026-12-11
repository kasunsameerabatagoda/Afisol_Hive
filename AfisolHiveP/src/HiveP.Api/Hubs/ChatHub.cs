using HiveP.Application.DTOs;
using HiveP.Application.Interfaces;
using HiveP.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace HiveP.Api.Hubs;

[Authorize]
public sealed class ChatHub : Hub, IChatHub
{
    private readonly IChatStore _store;
    private readonly IReadOnlyDictionary<AgentKind, IAgentService> _agentServices;
    private readonly IScopeEnforcer _scopeEnforcer;

    public ChatHub(IChatStore store, IEnumerable<IAgentService> agentServices, IScopeEnforcer scopeEnforcer)
    {
        _store = store;
        _agentServices = agentServices.GroupBy(s => s.Kind).ToDictionary(g => g.Key, g => g.First());
        _scopeEnforcer = scopeEnforcer;
    }

    private int AuthenticatedUserId()
        => int.TryParse(Context.UserIdentifier, out var uid)
            ? uid
            : throw new HubException("Unauthenticated connection.");

    public async Task JoinUserAsync(string? userId = null)
    {
        var uid = AuthenticatedUserId();
        if (!string.IsNullOrWhiteSpace(userId) && userId.Trim() != uid.ToString())
            throw new HubException("Forbidden: cannot subscribe to another user's group.");

        await Groups.AddToGroupAsync(Context.ConnectionId, $"user:{uid}");
    }

    public async Task JoinChatAsync(string chatId)
    {
        var uid = AuthenticatedUserId();
        if (!int.TryParse(chatId, out var cid) || !await _store.IsMemberAsync(cid, uid))
            throw new HubException("Forbidden: not a member of this chat.");

        await Groups.AddToGroupAsync(Context.ConnectionId, $"chat:{cid}");
    }

    public async Task LeaveChatAsync(string chatId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"chat:{chatId}");
    }

    public async Task SendMessageAsync(SendMessageRequest request)
    {
        var senderId = AuthenticatedUserId();

        if (!await _store.IsMemberAsync(request.ChatId, senderId))
            throw new HubException("Not a member of this chat.");

        int? safeReplyToId = request.ReplyToMessageId;
        if (safeReplyToId.HasValue)
        {
            var parent = await _store.GetMessageDtoAsync(safeReplyToId.Value);
            if (parent is null || parent.ChatId != request.ChatId)
                safeReplyToId = null;
        }

        var msg = await _store.AddMessageAsync(request.ChatId, senderId, request.Content, safeReplyToId);
        var sender = await _store.GetUserAsync(senderId);
        var dto = new MessageDto(msg.Id, msg.ChatId, msg.SenderId, sender?.DisplayName ?? "User", sender?.IsAgent ?? false, msg.Type, msg.Content, msg.Sequence, msg.Status, msg.CreatedAt);

        // Broadcast to chat group excluding sender
        await Clients.GroupExcept($"chat:{request.ChatId}", Context.ConnectionId).SendAsync("ReceiveMessage", dto);

        // Trigger contextual agent reply ONLY if an AI agent is a member of this chat (FIND-09)
        var members = await _store.GetChatMembersAsync(request.ChatId);
        var agentUser = members.FirstOrDefault(m => m.IsAgent && m.AgentKind == AgentKind.Gemini)
            ?? members.FirstOrDefault(m => m.IsAgent);
        if (agentUser is not null)
        {
            var kind = agentUser.AgentKind ?? AgentKind.Bob;
            if (_agentServices.TryGetValue(kind, out var agentService) || _agentServices.TryGetValue(AgentKind.Bob, out agentService))
            {
                var scopeCheck = await _scopeEnforcer.EnforceAgentPromptAsync(senderId, agentUser.DisplayName, request.Content);
                string replyText;
                if (!scopeCheck.IsAllowed)
                {
                    replyText = $"{agentUser.DisplayName}: {scopeCheck.BlockedResponse}";
                }
                else
                {
                    var recent = await _store.GetMessagesAsync(request.ChatId, limit: 20);
                    var agentReply = await agentService.ReplyAsync(new AgentContext(request.ChatId, msg.Id, request.Content, recent, safeReplyToId, senderId, sender?.DisplayName ?? "User", agentUser.Id, agentUser.DisplayName, kind, senderId));
                    replyText = agentReply.Content;
                }
                var agentMsg = await _store.AddMessageAsync(request.ChatId, agentUser.Id, replyText, msg.Id);
                var agentDto = new MessageDto(agentMsg.Id, agentMsg.ChatId, agentMsg.SenderId, agentUser.DisplayName, true, agentMsg.Type, agentMsg.Content, agentMsg.Sequence, agentMsg.Status, agentMsg.CreatedAt);

                await Clients.Group($"chat:{request.ChatId}").SendAsync("ReceiveMessage", agentDto);
            }
        }
    }

    public async Task SendAttachmentAsync(SendAttachmentRequest request)
    {
        var uid = AuthenticatedUserId();
        if (!await _store.IsMemberAsync(request.ChatId, uid))
            throw new HubException("Forbidden: not a member of this chat.");
        await Clients.Group($"chat:{request.ChatId}").SendAsync("AttachmentReady", new { request.FileName, request.ContentType });
    }

    public async Task SetTypingAsync(string chatId, bool isTyping)
    {
        var uid = AuthenticatedUserId();
        if (!int.TryParse(chatId, out var cid) || !await _store.IsMemberAsync(cid, uid))
            throw new HubException("Forbidden: not a member of this chat.");
        var sender = isTyping ? await _store.GetUserAsync(uid) : null;
        await Clients.GroupExcept($"chat:{cid}", Context.ConnectionId)
            .SendAsync("UserTyping", cid.ToString(), uid.ToString(), isTyping, sender?.DisplayName ?? "User");
    }

    public async Task MarkReadAsync(string chatId, string messageId)
    {
        var uid = AuthenticatedUserId();
        if (!int.TryParse(chatId, out var cid) || !await _store.IsMemberAsync(cid, uid))
            throw new HubException("Forbidden: not a member of this chat.");
        await Clients.Group($"chat:{cid}").SendAsync("MessageUpdated", new { chatId, messageId, Status = "Read" });
    }
}
