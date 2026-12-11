using HiveP.Application.DTOs;
using HiveP.Application.Interfaces;
using HiveP.Domain.Entities;
using HiveP.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HiveP.Infrastructure.Persistence;

public sealed class PostgresChatStore : IChatStore, ITaskStore, IAgentStore, IAccessKeyStore
{
    private readonly HivePDbContext _db;

    public PostgresChatStore(HivePDbContext db) => _db = db;

    public Task<User?> GetUserAsync(int userId, CancellationToken ct = default)
        => _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);

    public Task<User?> GetUserByEmailAsync(string email, CancellationToken ct = default)
        => _db.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == email.ToLower(), ct);

    public async Task<IReadOnlyList<User>> SearchUsersAsync(string query, CancellationToken ct = default)
    {
        var q = query.Trim().ToLower();
        return await _db.Users
            .Where(u => q == "" || u.DisplayName.ToLower().Contains(q) || u.Email.ToLower().Contains(q))
            .OrderBy(u => u.DisplayName)
            .ToListAsync(ct);
    }

    public async Task<User> GetDefaultAgentUserAsync(CancellationToken ct = default)
    {
        var bob = await _db.Users.FirstOrDefaultAsync(u => u.IsAgent && u.AgentKind == AgentKind.Bob, ct);
        if (bob is not null) return bob;

        bob = new User
        {
            Username = "bob",
            DisplayName = "BOB",
            Email = "bob@afisol.internal",
            IsAgent = true,
            AgentKind = AgentKind.Bob,
            Status = PresenceStatus.Online
        };
        _db.Users.Add(bob);
        await _db.SaveChangesAsync(ct);
        return bob;
    }

    public async Task<User?> GetAgentUserByKindAsync(AgentKind kind, CancellationToken ct = default)
    {
        var existing = await _db.Users.FirstOrDefaultAsync(u => u.IsAgent && u.AgentKind == kind, ct);
        if (existing is not null || kind != AgentKind.Gemini) return existing;

        var gemini = new User
        {
            Username = "gemini",
            DisplayName = "Gemini",
            Email = "gemini@afisol.internal",
            IsAgent = true,
            AgentKind = AgentKind.Gemini,
            Status = PresenceStatus.Online
        };
        _db.Users.Add(gemini);
        await _db.SaveChangesAsync(ct);
        return gemini;
    }

    public async Task<IReadOnlyList<User>> GetChatMembersAsync(int chatId, CancellationToken ct = default)
    {
        var userIds = await _db.ChatMembers.Where(m => m.ChatId == chatId).Select(m => m.UserId).ToListAsync(ct);
        return await _db.Users.Where(u => userIds.Contains(u.Id)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Chat>> GetUserChatsAsync(int userId, CancellationToken ct = default)
    {
        var chatIds = await _db.ChatMembers.Where(m => m.UserId == userId).Select(m => m.ChatId).ToListAsync(ct);
        return await _db.Chats.Where(c => chatIds.Contains(c.Id)).OrderByDescending(c => c.UpdatedAt).ToListAsync(ct);
    }

    public Task<Chat?> GetChatAsync(int chatId, CancellationToken ct = default)
        => _db.Chats.Include(c => c.Members).FirstOrDefaultAsync(c => c.Id == chatId, ct);

    public async Task<Chat> CreateChatAsync(ChatType type, string name, int creatorId, IEnumerable<int> memberIds, CancellationToken ct = default)
    {
        var distinctOthers = memberIds.Where(id => id != creatorId).Distinct().ToList();
        if (type == ChatType.Direct && distinctOthers.Count == 1)
        {
            var targetId = distinctOthers[0];
            var candidateIds = await _db.ChatMembers
                .Where(m => m.UserId == creatorId)
                .Select(m => m.ChatId)
                .ToListAsync(ct);
            var existing = await _db.Chats
                .Include(c => c.Members)
                .Where(c => candidateIds.Contains(c.Id) && c.Type == ChatType.Direct)
                .ToListAsync(ct);
            var match = existing.FirstOrDefault(c => c.Members.Count == 2 && c.Members.Any(m => m.UserId == targetId));
            if (match is not null) return match;
        }

        var chat = new Chat { Type = type, Name = name };
        _db.Chats.Add(chat);
        await _db.SaveChangesAsync(ct);

        _db.ChatMembers.Add(new ChatMember { ChatId = chat.Id, UserId = creatorId, Role = ChatMemberRole.Owner });
        foreach (var uid in distinctOthers)
        {
            _db.ChatMembers.Add(new ChatMember { ChatId = chat.Id, UserId = uid, Role = ChatMemberRole.Member });
        }
        await _db.SaveChangesAsync(ct);
        return chat;
    }

    public async Task AddMemberAsync(int chatId, int userId, CancellationToken ct = default)
    {
        if (!await IsMemberAsync(chatId, userId, ct))
        {
            _db.ChatMembers.Add(new ChatMember { ChatId = chatId, UserId = userId });
            await _db.SaveChangesAsync(ct);
        }
    }

    public Task<bool> IsMemberAsync(int chatId, int userId, CancellationToken ct = default)
        => _db.ChatMembers.AnyAsync(m => m.ChatId == chatId && m.UserId == userId, ct);

    public async Task ClearChatMessagesAsync(int chatId, CancellationToken ct = default)
    {
        await _db.Messages.Where(m => m.ChatId == chatId).ExecuteDeleteAsync(ct);
    }

    public async Task DeleteChatAsync(int chatId, CancellationToken ct = default)
    {
        await _db.Chats.Where(c => c.Id == chatId).ExecuteDeleteAsync(ct);
    }

    public async Task<Message> AddMessageAsync(int chatId, int senderId, string content, int? replyToId = null, MessageType type = MessageType.Text, string? forwardedFrom = null, CancellationToken ct = default)
    {
        var maxSeq = await _db.Messages.Where(m => m.ChatId == chatId).MaxAsync(m => (long?)m.Sequence, ct) ?? 0;
        var msg = new Message
        {
            ChatId = chatId,
            SenderId = senderId,
            Type = type,
            Content = content,
            ReplyToMessageId = replyToId,
            ForwardedFrom = forwardedFrom,
            Sequence = maxSeq + 1,
            Status = MessageDeliveryStatus.Sent
        };
        _db.Messages.Add(msg);
        await _db.SaveChangesAsync(ct);
        return msg;
    }

    public async Task<bool?> ToggleStarMessageAsync(int chatId, int messageId, CancellationToken ct = default)
    {
        var msg = await _db.Messages.FirstOrDefaultAsync(m => m.ChatId == chatId && m.Id == messageId && m.DeletedAt == null, ct);
        if (msg is null) return null;
        msg.IsStarred = !msg.IsStarred;
        await _db.SaveChangesAsync(ct);
        return msg.IsStarred;
    }

    public async Task<IReadOnlyList<ReactionSummaryDto>?> ToggleReactionAsync(int chatId, int messageId, int userId, string emoji, CancellationToken ct = default)
    {
        var exists = await _db.Messages.AnyAsync(m => m.ChatId == chatId && m.Id == messageId && m.DeletedAt == null, ct);
        if (!exists) return null;

        var trimmed = emoji.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > 16) return null;

        var existing = await _db.MessageReactions
            .FirstOrDefaultAsync(r => r.MessageId == messageId && r.UserId == userId && r.Emoji == trimmed, ct);

        if (existing is not null)
        {
            _db.MessageReactions.Remove(existing);
        }
        else
        {
            _db.MessageReactions.Add(new MessageReaction
            {
                MessageId = messageId,
                UserId = userId,
                Emoji = trimmed
            });
        }

        await _db.SaveChangesAsync(ct);

        var rows = await _db.MessageReactions
            .Where(r => r.MessageId == messageId)
            .OrderBy(r => r.CreatedAt)
            .ToListAsync(ct);
        var users = await _db.Users.ToDictionaryAsync(u => u.Id, ct);
        return GroupReactions(rows, users);
    }

    private static List<ReactionSummaryDto> GroupReactions(IEnumerable<MessageReaction> rows, Dictionary<int, User> users)
        => rows
            .GroupBy(r => r.Emoji)
            .Select(g => new ReactionSummaryDto(
                g.Key,
                g.Count(),
                g.Select(r => r.UserId).ToList(),
                g.Select(r => users.TryGetValue(r.UserId, out var u) ? u.DisplayName : "User").ToList()))
            .ToList();

    public async Task<bool> DeleteMessageAsync(int chatId, int messageId, CancellationToken ct = default)
    {
        var msg = await _db.Messages.FirstOrDefaultAsync(m => m.ChatId == chatId && m.Id == messageId && m.DeletedAt == null, ct);
        if (msg is null) return false;
        msg.DeletedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<Attachment> AddAttachmentAsync(int messageId, string fileName, string contentType, long sizeBytes, string storageUrl, CancellationToken ct = default)
    {
        var att = new Attachment { MessageId = messageId, FileName = fileName, ContentType = contentType, SizeBytes = sizeBytes, StorageUrl = storageUrl, ScanStatus = ScanStatus.Clean };
        _db.Attachments.Add(att);
        await _db.SaveChangesAsync(ct);
        return att;
    }

    public Task<Attachment?> GetAttachmentAsync(int attachmentId, CancellationToken ct = default)
        => _db.Attachments.FirstOrDefaultAsync(a => a.Id == attachmentId, ct);

    public async Task<int?> GetChatIdForAttachmentAsync(int attachmentId, CancellationToken ct = default)
    {
        var msgId = await _db.Attachments.Where(a => a.Id == attachmentId).Select(a => (int?)a.MessageId).FirstOrDefaultAsync(ct);
        if (msgId is null) return null;
        return await _db.Messages.Where(m => m.Id == msgId.Value && m.DeletedAt == null).Select(m => (int?)m.ChatId).FirstOrDefaultAsync(ct);
    }

    public async Task<DocumentAnalysis> AddAnalysisAsync(int messageId, DocumentUnderstanding understanding, CancellationToken ct = default)
    {
        var analysis = new DocumentAnalysis { MessageId = messageId, Summary = understanding.Summary, DetailedAnalysis = understanding.DetailedAnalysis, KeyPoints = understanding.KeyPoints.ToList(), SuggestedActions = understanding.SuggestedActions.ToList() };
        _db.DocumentAnalyses.Add(analysis);
        await _db.SaveChangesAsync(ct);
        return analysis;
    }

    public Task<DocumentAnalysis?> GetAnalysisForMessageAsync(int messageId, CancellationToken ct = default)
        => _db.DocumentAnalyses.FirstOrDefaultAsync(a => a.MessageId == messageId, ct);

    public async Task<MessageDto?> GetMessageDtoAsync(int messageId, CancellationToken ct = default)
    {
        var msg = await _db.Messages.Include(m => m.Attachments).Include(m => m.Reactions).FirstOrDefaultAsync(m => m.Id == messageId && m.DeletedAt == null, ct);
        if (msg is null) return null;
        var users = await _db.Users.ToDictionaryAsync(u => u.Id, ct);
        return await MapDtoAsync(msg, users, ct);
    }

    public async Task<IReadOnlyList<MessageDto>> GetMessagesAsync(int chatId, long? beforeSequence = null, int limit = 50, CancellationToken ct = default)
    {
        var query = _db.Messages.Include(m => m.Attachments).Include(m => m.Reactions).Where(m => m.ChatId == chatId && m.DeletedAt == null);
        if (beforeSequence.HasValue) query = query.Where(m => m.Sequence < beforeSequence.Value);

        var rows = await query.OrderByDescending(m => m.Sequence).Take(limit).OrderBy(m => m.Sequence).ToListAsync(ct);
        var users = await _db.Users.ToDictionaryAsync(u => u.Id, ct);
        var result = new List<MessageDto>(rows.Count);
        foreach (var m in rows) result.Add(await MapDtoAsync(m, users, ct));
        return result;
    }

    public async Task<IReadOnlyList<MessageDto>> GetMessagesAfterSequenceAsync(int chatId, long lastKnownSequence, CancellationToken ct = default)
    {
        var rows = await _db.Messages.Include(m => m.Attachments).Include(m => m.Reactions).Where(m => m.ChatId == chatId && m.DeletedAt == null && m.Sequence > lastKnownSequence).OrderBy(m => m.Sequence).ToListAsync(ct);
        var users = await _db.Users.ToDictionaryAsync(u => u.Id, ct);
        var result = new List<MessageDto>(rows.Count);
        foreach (var m in rows) result.Add(await MapDtoAsync(m, users, ct));
        return result;
    }

    private async Task<MessageDto> MapDtoAsync(Message m, Dictionary<int, User> users, CancellationToken ct)
    {
        users.TryGetValue(m.SenderId, out var u);
        var atts = m.Attachments
            .Select(a => new AttachmentDto(a.Id, a.FileName, a.ContentType, a.SizeBytes, $"/api/attachments/{a.Id}"))
            .ToList();
        string? replyToText = null;
        if (m.ReplyToMessageId.HasValue)
        {
            var parent = await _db.Messages.Include(x => x.Attachments).FirstOrDefaultAsync(x => x.Id == m.ReplyToMessageId.Value && x.ChatId == m.ChatId && x.DeletedAt == null, ct);
            if (parent is not null)
            {
                users.TryGetValue(parent.SenderId, out var pu);
                var pSummary = parent.Attachments.Count > 0
                    ? $"[{(parent.Attachments.Any(a => a.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)) ? "Image" : "File")}: {string.Join(", ", parent.Attachments.Select(a => a.FileName))}] {parent.Content}"
                    : parent.Content;
                replyToText = $"{pu?.DisplayName ?? "User"}: {(pSummary.Length > 120 ? pSummary[..120] + "..." : pSummary)}";
            }
        }
        var reactions = GroupReactions(m.Reactions, users);
        return new MessageDto(
            m.Id, m.ChatId, m.SenderId, u?.DisplayName ?? "User", u?.IsAgent ?? false,
            m.Type, m.Content, m.Sequence, m.Status, m.CreatedAt,
            m.ReplyToMessageId, replyToText, m.ForwardedFrom, m.IsStarred,
            atts.Count > 0 ? atts : null,
            reactions.Count > 0 ? reactions : null);
    }

    public async Task<IReadOnlyList<ProjectTask>> GetTasksAsync(CancellationToken ct = default)
        => await _db.ProjectTasks.OrderByDescending(t => t.CreatedAt).ToListAsync(ct);

    public async Task<ProjectTask> CreateTaskAsync(string title, TaskPriority priority, int? assigneeId, int startDay, int durationDays, int estimatedHours, int? sourceMessageId = null, CancellationToken ct = default)
    {
        var t = new ProjectTask { Title = title, Priority = priority, AssigneeId = assigneeId, StartDay = startDay, DurationDays = durationDays, EstimatedHours = estimatedHours, SourceMessageId = sourceMessageId };
        _db.ProjectTasks.Add(t);
        await _db.SaveChangesAsync(ct);
        return t;
    }

    public async Task<ProjectTask?> UpdateTaskAsync(int taskId, TaskWorkflowStatus? status, int? assigneeId, int? startDay, int? durationDays, CancellationToken ct = default)
    {
        var t = await _db.ProjectTasks.FirstOrDefaultAsync(x => x.Id == taskId, ct);
        if (t is null) return null;
        if (status.HasValue) t.Status = status.Value;
        if (assigneeId.HasValue) t.AssigneeId = assigneeId.Value;
        if (startDay.HasValue) t.StartDay = startDay.Value;
        if (durationDays.HasValue) t.DurationDays = durationDays.Value;
        await _db.SaveChangesAsync(ct);
        return t;
    }

    public async Task<bool> DeleteTaskAsync(int taskId, CancellationToken ct = default)
    {
        var deleted = await _db.ProjectTasks.Where(x => x.Id == taskId).ExecuteDeleteAsync(ct);
        return deleted > 0;
    }

    public async Task<(IReadOnlyList<string> Changes, string Summary)> OptimizeWorkloadAsync(CancellationToken ct = default)
    {
        var devs = await _db.Users.Where(u => u.Role == UserRole.Developer && !u.IsAgent).ToListAsync(ct);
        var tasks = await _db.ProjectTasks.Where(t => t.Status != TaskWorkflowStatus.Done).ToListAsync(ct);
        var hours = devs.ToDictionary(d => d.Id, d => tasks.Where(t => t.AssigneeId == d.Id).Sum(t => t.EstimatedHours));
        var changes = new List<string>();

        foreach (var dev in devs)
        {
            if (hours[dev.Id] > 40)
            {
                var movable = tasks.FirstOrDefault(t => t.AssigneeId == dev.Id && t.Status == TaskWorkflowStatus.Open);
                var target = devs.OrderBy(d => hours[d.Id]).FirstOrDefault();
                if (movable != null && target != null && target.Id != dev.Id)
                {
                    movable.AssigneeId = target.Id;
                    movable.StartDay = Math.Min(10, movable.StartDay + 3);
                    hours[dev.Id] -= movable.EstimatedHours;
                    hours[target.Id] += movable.EstimatedHours;
                    changes.Add($"Reassigned \"{movable.Title}\" ({movable.EstimatedHours}h) from {dev.DisplayName} -> {target.DisplayName}");
                }
            }
        }
        await _db.SaveChangesAsync(ct);
        var summary = changes.Count > 0 ? $"AI Optimizer balanced workload: {string.Join("; ", changes)}." : "All developers are within 40h/week capacity.";
        return (changes, summary);
    }

    public async Task<IReadOnlyList<AgentDefinition>> GetAgentsAsync(CancellationToken ct = default)
        => await _db.Agents.OrderBy(a => a.Name).ToListAsync(ct);

    public async Task<AgentDefinition> UpsertAgentAsync(AgentDefinition agent, CancellationToken ct = default)
    {
        var existing = await _db.Agents.FirstOrDefaultAsync(a => a.Id == agent.Id, ct);
        if (existing is null) _db.Agents.Add(agent);
        else
        {
            existing.Name = agent.Name;
            existing.AgentType = agent.AgentType;
            existing.OwnerName = agent.OwnerName;
            existing.Description = agent.Description;
            existing.Provider = agent.Provider;
            existing.EndpointUrl = agent.EndpointUrl;
            existing.IsEnabled = agent.IsEnabled;
        }
        await _db.SaveChangesAsync(ct);
        return agent;
    }

    public async Task DeleteAgentAsync(int id, CancellationToken ct = default)
    {
        await _db.Agents.Where(a => a.Id == id).ExecuteDeleteAsync(ct);
    }

    public async Task<IReadOnlyList<AgentAccessKey>> GetAccessKeysAsync(CancellationToken ct = default)
        => await _db.AccessKeys.ToListAsync(ct);

    public async Task<AgentAccessKey> CreateAccessKeyAsync(int agentId, string keyName, string expiresAt, string? secretKey = null, CancellationToken ct = default)
    {
        var agent = await _db.Agents.FirstOrDefaultAsync(a => a.Id == agentId, ct);
        var trimmedSecret = string.IsNullOrWhiteSpace(secretKey) ? null : secretKey.Trim();
        // Secrets arrive encrypted marker-prefixed ("enc1:...") from the BLL;
        // never derive a preview from ciphertext. Legacy plaintext previews
        // are truncated to 4 chars.
        var preview = trimmedSecret is not null
            ? (trimmedSecret.StartsWith("enc1:", StringComparison.Ordinal)
                ? "••••••••"
                : (trimmedSecret.Length > 4 ? $"{trimmedSecret[..4]}..." : "***"))
            : $"ak_live_{Guid.NewGuid().ToString("N")[..8]}...";
        var key = new AgentAccessKey
        {
            AgentId = agentId,
            AgentName = agent?.Name ?? "AI Agent",
            AgentDescription = agent?.Description ?? "",
            KeyName = keyName,
            TokenPreview = preview,
            SecretKey = trimmedSecret,
            CreatedAt = DateTime.UtcNow.ToString("MM/dd/yyyy, hh:mm tt"),
            ExpiresAt = expiresAt,
            Status = "Active"
        };
        _db.AccessKeys.Add(key);
        await _db.SaveChangesAsync(ct);
        return key;
    }

    public async Task<AgentAccessKey?> UpdateAccessKeyAsync(int id, int agentId, string keyName, string expiresAt, string status, string? secretKey = null, CancellationToken ct = default)
    {
        var existing = await _db.AccessKeys.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (existing is null) return null;

        var agent = await _db.Agents.FirstOrDefaultAsync(a => a.Id == agentId, ct);
        existing.AgentId = agentId;
        if (agent is not null)
        {
            existing.AgentName = agent.Name;
            existing.AgentDescription = agent.Description;
        }
        existing.KeyName = keyName;
        existing.ExpiresAt = expiresAt;
        existing.Status = status;

        var trimmedSecret = string.IsNullOrWhiteSpace(secretKey) ? null : secretKey.Trim();
        if (trimmedSecret is not null)
        {
            existing.SecretKey = trimmedSecret;
            existing.TokenPreview = trimmedSecret.Length > 11 ? $"{trimmedSecret[..11]}..." : trimmedSecret;
        }

        await _db.SaveChangesAsync(ct);
        return existing;
    }

    public async Task<string?> GetActiveSecretForAgentAsync(string agentName, CancellationToken ct = default)
    {
        var match = await _db.AccessKeys
            .Where(k => k.Status == "Active" && k.AgentName.ToLower() == agentName.ToLower() && k.SecretKey != null)
            .FirstOrDefaultAsync(ct);
        return match?.SecretKey;
    }

    public async Task<AccessKeySecretRecord?> GetAccessKeySecretRecordAsync(int keyId, CancellationToken ct = default)
    {
        var match = await _db.AccessKeys.AsNoTracking().FirstOrDefaultAsync(k => k.Id == keyId, ct);
        return match is null
            ? null
            : new AccessKeySecretRecord(match.Id, match.AgentId, match.AgentName, match.SecretKey, match.ExpiresAt, match.Status);
    }

    public async Task<IReadOnlyList<AccessKeySecretRecord>> GetActiveAccessKeySecretsAsync(CancellationToken ct = default)
    {
        return await _db.AccessKeys.AsNoTracking()
            .Where(k => k.Status == "Active" && k.SecretKey != null && k.SecretKey != string.Empty)
            .OrderByDescending(k => k.Id)
            .Select(k => new AccessKeySecretRecord(k.Id, k.AgentId, k.AgentName, k.SecretKey, k.ExpiresAt, k.Status))
            .ToListAsync(ct);
    }

    public async Task<bool> RevokeAccessKeyAsync(int id, CancellationToken ct = default)
    {
        var k = await _db.AccessKeys.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (k is null) return false;
        k.Status = "Revoked";
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> DeleteAccessKeyAsync(int id, CancellationToken ct = default)
    {
        var deleted = await _db.AccessKeys.Where(k => k.Id == id).ExecuteDeleteAsync(ct);
        return deleted > 0;
    }

    public async Task SeedDefaultsAsync(CancellationToken ct = default)
    {
        if (await _db.Users.AnyAsync(u => !u.IsAgent, ct)) return;

        var bob = await GetDefaultAgentUserAsync(ct);
        var gemini = (await GetAgentUserByKindAsync(AgentKind.Gemini, ct))!;
        var jake = new User { Username = "jake", DisplayName = "Jake", Email = "jake@hivep.dev", Role = UserRole.Developer, Status = PresenceStatus.Online };
        var mia = new User { Username = "mia", DisplayName = "Mia", Email = "mia@hivep.dev", Role = UserRole.Developer, Status = PresenceStatus.Online };
        var priya = new User { Username = "priya", DisplayName = "Priya", Email = "priya@hivep.dev", Role = UserRole.BusinessAnalyst, Status = PresenceStatus.Online };
        var sarah = new User { Username = "sarah", DisplayName = "Sarah", Email = "sarah@hivep.dev", Role = UserRole.Sales, Status = PresenceStatus.Away };
        var kasun = new User { Username = "kasun", DisplayName = "Kasun", Email = "kasun@hivep.dev", Role = UserRole.Admin, Status = PresenceStatus.Online };
        _db.Users.AddRange(jake, mia, priya, sarah, kasun);
        await _db.SaveChangesAsync(ct);

        var bobChat = await CreateChatAsync(ChatType.Direct, "BOB (AI Chat Agent)", jake.Id, new[] { bob.Id }, ct);
        var geminiChat = await CreateChatAsync(ChatType.Direct, "Gemini (AI Agent)", jake.Id, new[] { gemini.Id }, ct);
        var groupChat = await CreateChatAsync(ChatType.Group, "Atlas 2.0 (#atlas-launch)", priya.Id, new[] { jake.Id, mia.Id, sarah.Id }, ct);
        await CreateChatAsync(ChatType.Direct, "Priya & Jake", priya.Id, new[] { jake.Id }, ct);

        await AddMessageAsync(bobChat.Id, bob.Id, "Hi Jake! I am BOB. Ask me to create, update, or list tasks—or attach an image or document for analysis.", ct: ct);
        await AddMessageAsync(geminiChat.Id, gemini.Id, "Hi Jake! I am Gemini. Ask me anything or attach an image or PDF and I will reply directly.", ct: ct);
        await AddMessageAsync(groupChat.Id, priya.Id, "Team, let's finalize the Atlas 2.0 auth fixes and pricing before Dec 10.", ct: ct);
        await AddMessageAsync(groupChat.Id, bob.Id, "BOB: Context loaded for Atlas 2.0. Ready to analyse any attached specs or screenshots.", ct: ct);

        _db.ProjectTasks.AddRange(
            new ProjectTask { Title = "Fix the last two auth bugs", Status = TaskWorkflowStatus.InProgress, Priority = TaskPriority.High, AssigneeId = jake.Id, StartDay = 1, DurationDays = 5, EstimatedHours = 22 },
            new ProjectTask { Title = "API rate-limit & load test", Status = TaskWorkflowStatus.Open, Priority = TaskPriority.High, AssigneeId = jake.Id, StartDay = 3, DurationDays = 4, EstimatedHours = 20 },
            new ProjectTask { Title = "Finish screens before launch", Status = TaskWorkflowStatus.Open, Priority = TaskPriority.Normal, AssigneeId = mia.Id, StartDay = 2, DurationDays = 4, EstimatedHours = 16 },
            new ProjectTask { Title = "Confirm the launch date", Status = TaskWorkflowStatus.InProgress, Priority = TaskPriority.Normal, AssigneeId = priya.Id, StartDay = 4, DurationDays = 5, EstimatedHours = 14 },
            new ProjectTask { Title = "Lock the pricing page", Status = TaskWorkflowStatus.Done, Priority = TaskPriority.Normal, AssigneeId = sarah.Id, StartDay = 1, DurationDays = 2, EstimatedHours = 8 }
        );

        var aBob = new AgentDefinition { Name = "BOB", AgentType = "System Agent", OwnerName = "Kasun", Description = "Create/update/query tasks and analyse attached images & documents in chat.", Provider = "AFISOL AI", EndpointUrl = "https://api.afisol.internal/agents/bob", IsEnabled = true };
        var aGem = new AgentDefinition { Name = "Gemini", AgentType = "External AI Agent", OwnerName = "Kasun", Description = "Google Gemini multimodal AI chat agent for Q&A, images, PDFs, and tasks.", Provider = "Google Gemini", EndpointUrl = "https://generativelanguage.googleapis.com/v1beta/models/gemini-flash-lite-latest:generateContent", IsEnabled = true };
        var aBa = new AgentDefinition { Name = "Business Analyst Agent", AgentType = "System Agent", OwnerName = "Kasun", Description = "Break down requirements into clear tasks and assign them to developers.", Provider = "AFISOL AI", EndpointUrl = "https://api.afisol.internal/agents/ba", IsEnabled = true };
        var aSales = new AgentDefinition { Name = "Sales Agent", AgentType = "System Agent", OwnerName = "Kasun", Description = "Log client questions, link them to engineering tasks, and alert on task completion.", Provider = "AFISOL AI", EndpointUrl = "https://api.afisol.internal/agents/sales", IsEnabled = true };
        var aRep = new AgentDefinition { Name = "Reporting Agent", AgentType = "System Agent", OwnerName = "Kasun", Description = "Summarize sprint progress, open questions, and update the Atlas 2.0 Launch Plan artifact.", Provider = "AFISOL AI", EndpointUrl = "https://api.afisol.internal/agents/reporting", IsEnabled = true };
        _db.Agents.AddRange(aBob, aGem, aBa, aSales, aRep);
        await _db.SaveChangesAsync(ct);

        // NOTE: the live GEMINI_API_KEY is read from the environment by
        // GeminiAgentService directly. It must NOT be copied into the DB.
        var envGeminiKey = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
        _db.AccessKeys.AddRange(
            new AgentAccessKey { AgentId = aGem.Id, AgentName = "Gemini", AgentDescription = aGem.Description, KeyName = "Gemini API Key", TokenPreview = string.IsNullOrWhiteSpace(envGeminiKey) ? "env:GEMINI_API_KEY (unset)" : "env:GEMINI_API_KEY (set)", SecretKey = null, CreatedAt = DateTime.UtcNow.ToString("MM/dd/yyyy, hh:mm tt"), ExpiresAt = "01/25/2027", Status = "Active" },
            new AgentAccessKey { AgentId = aRep.Id, AgentName = "Reporting Agent", AgentDescription = aRep.Description, KeyName = "Milestone Auto-Sync Service", TokenPreview = "ak_live_3f88kL9w...", CreatedAt = "11/14/2026, 02:02 AM", ExpiresAt = "01/23/2027", Status = "Active" },
            new AgentAccessKey { AgentId = aSales.Id, AgentName = "Sales Agent", AgentDescription = aSales.Description, KeyName = "Sales CRM Connector", TokenPreview = "ak_live_E5dsAJYX...", CreatedAt = "11/24/2026, 02:16 AM", ExpiresAt = "01/22/2027", Status = "Active" },
            new AgentAccessKey { AgentId = aBa.Id, AgentName = "Business Analyst Agent", AgentDescription = aBa.Description, KeyName = "BA Spec Sync Key", TokenPreview = "ak_live_VGNwSILv...", CreatedAt = "11/25/2026, 05:35 PM", ExpiresAt = "01/25/2027", Status = "Active" }
        );
        await _db.SaveChangesAsync(ct);
    }
}
