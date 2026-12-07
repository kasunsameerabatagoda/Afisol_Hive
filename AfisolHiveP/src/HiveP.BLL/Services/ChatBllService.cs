using HiveP.Application.DTOs;
using HiveP.Application.Interfaces;
using HiveP.DAL.Repositories;
using HiveP.Domain.Entities;
using HiveP.Domain.Enums;

namespace HiveP.BLL.Services;

/// <summary>
/// Business Logic Layer (BLL) — enforces per-user chat isolation, RBAC, and delegates persistence to DAL Stored Procedures.
/// </summary>
public sealed class ChatBllService
{
    private readonly IChatStore _store;
    private readonly IReadOnlyDictionary<AgentKind, IAgentService> _agentServices;
    private readonly StoredProcRepository? _spRepo;
    private readonly IScopeEnforcer? _scopeEnforcer;

    public ChatBllService(IChatStore store, IEnumerable<IAgentService> agentServices, StoredProcRepository? spRepo = null, IScopeEnforcer? scopeEnforcer = null)
    {
        _store = store;
        _agentServices = agentServices.GroupBy(s => s.Kind).ToDictionary(g => g.Key, g => g.First());
        _spRepo = spRepo;
        _scopeEnforcer = scopeEnforcer;
    }

    public async Task<IReadOnlyList<Chat>> GetUserChatsAsync(int userId, CancellationToken ct = default)
    {
        var chats = _spRepo is not null
            ? await _spRepo.GetUserChatsAsync(userId, ct)
            : await _store.GetUserChatsAsync(userId, ct);

        var projected = new List<Chat>(chats.Count);
        foreach (var c in chats)
        {
            projected.Add(await ProjectChatForUserAsync(c, userId, ct));
        }
        return projected;
    }

    public async Task<Chat> CreateChatAsync(ChatType type, string name, int creatorId, IEnumerable<int> memberIds, CancellationToken ct = default)
    {
        var chat = await _store.CreateChatAsync(type, name, creatorId, memberIds, ct);
        if (_spRepo is not null)
        {
            await _spRepo.CreateChatAsync(chat.Id, type, name, creatorId, memberIds.ToArray(), ct);
        }
        return await ProjectChatForUserAsync(chat, creatorId, ct);
    }

    private async Task<Chat> ProjectChatForUserAsync(Chat c, int viewerUserId, CancellationToken ct)
    {
        var displayName = c.Name;
        if (c.Type == ChatType.Direct)
        {
            var members = await _store.GetChatMembersAsync(c.Id, ct);
            var peer = members.FirstOrDefault(m => m.Id != viewerUserId);
            if (peer is not null)
            {
                displayName = peer.IsAgent ? $"{peer.DisplayName} (AI Agent)" : peer.DisplayName;
            }
        }
        return new Chat
        {
            Id = c.Id,
            Type = c.Type,
            Name = displayName,
            LastMessageId = c.LastMessageId,
            UpdatedAt = c.UpdatedAt
        };
    }

    public async Task<(MessageDto UserMessage, MessageDto? AgentReply)> SendMessageWithAgentAsync(int chatId, int senderId, string content, int? replyToId = null, string? forwardedFrom = null, CancellationToken ct = default)
    {
        var (userMsg, replies) = await SendMessageWithAgentsAsync(chatId, senderId, content, replyToId, forwardedFrom, ct);
        return (userMsg, replies.FirstOrDefault());
    }

    public async Task<(MessageDto UserMessage, IReadOnlyList<MessageDto> AgentReplies)> SendMessageWithAgentsAsync(int chatId, int senderId, string content, int? replyToId = null, string? forwardedFrom = null, CancellationToken ct = default)
    {
        if (!await _store.IsMemberAsync(chatId, senderId, ct))
            throw new UnauthorizedAccessException("User is not a member of this chat.");

        if (replyToId.HasValue)
        {
            var parent = await _store.GetMessageDtoAsync(replyToId.Value, ct);
            if (parent is null || parent.ChatId != chatId)
                replyToId = null;
        }

        var msg = await _store.AddMessageAsync(chatId, senderId, content, replyToId, forwardedFrom: forwardedFrom, ct: ct);
        var userDto = (await _store.GetMessageDtoAsync(msg.Id, ct))!;

        var members = await _store.GetChatMembersAsync(chatId, ct);
        var agentMembers = members.Where(m => m.IsAgent).ToList();
        var mentionedAgents = agentMembers
            .Where(m => content.Contains($"@{m.DisplayName}", StringComparison.OrdinalIgnoreCase)
                || (!string.IsNullOrWhiteSpace(m.Username) && content.Contains($"@{m.Username}", StringComparison.OrdinalIgnoreCase)))
            .ToList();

        List<User> targetAgents;
        if (mentionedAgents.Count > 0)
        {
            targetAgents = mentionedAgents;
        }
        else if (agentMembers.Any(m => m.AgentKind == AgentKind.Gemini) && _agentServices.ContainsKey(AgentKind.Gemini))
        {
            targetAgents = agentMembers.Where(m => m.AgentKind == AgentKind.Gemini).ToList();
        }
        else
        {
            targetAgents = agentMembers;
        }

        var replies = new List<MessageDto>();
        foreach (var agentMember in targetAgents)
        {
            var kind = agentMember.AgentKind ?? AgentKind.Bob;
            if (!_agentServices.TryGetValue(kind, out var service)
                && !_agentServices.TryGetValue(AgentKind.Bob, out service))
            {
                continue;
            }

            if (_scopeEnforcer is not null)
            {
                var scopeCheck = await _scopeEnforcer.EnforceAgentPromptAsync(senderId, agentMember.DisplayName, content, ct);
                if (!scopeCheck.IsAllowed)
                {
                    var blockedMsg = await _store.AddMessageAsync(chatId, agentMember.Id, $"{agentMember.DisplayName}: {scopeCheck.BlockedResponse}", replyToId ?? msg.Id, ct: ct);
                    replies.Add((await _store.GetMessageDtoAsync(blockedMsg.Id, ct))!);
                    continue;
                }
            }

            var recent = await _store.GetMessagesAsync(chatId, limit: 20, ct: ct);
            var agentContext = new AgentContext(chatId, msg.Id, content, recent, replyToId, senderId, userDto.SenderName, agentMember.Id, agentMember.DisplayName, kind, senderId);
            var agentReply = await service.ReplyAsync(agentContext, ct);
            var agentMsg = await _store.AddMessageAsync(chatId, agentMember.Id, agentReply.Content, replyToId ?? msg.Id, ct: ct);
            replies.Add((await _store.GetMessageDtoAsync(agentMsg.Id, ct))!);
        }

        return (userDto, replies);
    }
}
