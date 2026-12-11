using System.Collections.Concurrent;
using HiveP.Application.DTOs;
using HiveP.Application.Interfaces;
using HiveP.Domain.Entities;
using HiveP.Domain.Enums;

namespace HiveP.Infrastructure.Persistence;

public sealed class InMemoryChatStore : IChatStore, ITaskStore, IAgentStore, IAccessKeyStore, IMcpToolStore, IConnectorStore
{
    private readonly ConcurrentDictionary<int, User> _users = new();
    private readonly ConcurrentDictionary<int, Chat> _chats = new();
    private readonly ConcurrentDictionary<int, long> _sequences = new();
    private readonly List<ChatMember> _members = new();
    private readonly List<Message> _messages = new();
    private readonly List<MessageReaction> _reactions = new();
    private readonly List<Attachment> _attachments = new();
    private readonly List<DocumentAnalysis> _analyses = new();
    private readonly List<ProjectTask> _tasks = new();
    private readonly List<AgentDefinition> _agents = new();
    private readonly List<AgentAccessKey> _keys = new();
    private readonly List<McpServerDefinition> _mcpServers = new();
    private readonly List<McpToolDefinition> _mcpTools = new();
    private readonly Dictionary<int, HashSet<int>> _toolBindings = new();
    private readonly List<ConnectorApiDefinition> _connectorApis = new();
    private readonly List<ConnectorDataSourceDefinition> _connectorDataSources = new();
    private readonly List<ConnectorTableMapping> _connectorMappings = new();
    private readonly List<ConnectorSyncLog> _connectorSyncLogs = new();
    private readonly object _lock = new();

    private int _nextChatId = 10;
    private int _nextMessageId = 10;
    private int _nextReactionId = 1;
    private int _nextAttachmentId = 1;
    private int _nextAnalysisId = 1;
    private int _nextTaskId = 10;
    private int _nextAgentId = 10;
    private int _nextKeyId = 10;
    private int _nextMcpServerId = 1;
    private int _nextMcpToolId = 10;
    private int _nextConnectorApiId = 1;
    private int _nextConnectorDsId = 1;
    private int _nextConnectorMappingId = 1;
    private int _nextConnectorLogId = 1;

    public const int BobUserId = 100;
    public const int GeminiUserId = 101;
    public const int JakeUserId = 1;
    public const int MiaUserId = 2;
    public const int PriyaUserId = 3;
    public const int SarahUserId = 4;
    public const int KasunUserId = 5;

    public InMemoryChatStore()
    {
        SeedDefaults();
    }

    private void SeedDefaults()
    {
        _users[BobUserId] = new User { Id = BobUserId, Username = "bob", DisplayName = "BOB", Email = "bob@afisol.internal", IsAgent = true, AgentKind = AgentKind.Bob, Status = PresenceStatus.Online };
        _users[GeminiUserId] = new User { Id = GeminiUserId, Username = "gemini", DisplayName = "Gemini", Email = "gemini@afisol.internal", IsAgent = true, AgentKind = AgentKind.Gemini, Status = PresenceStatus.Online };
        _users[JakeUserId] = new User { Id = JakeUserId, Username = "jake", DisplayName = "Jake", Email = "jake@hivep.dev", Role = UserRole.Developer, Status = PresenceStatus.Online };
        _users[MiaUserId] = new User { Id = MiaUserId, Username = "mia", DisplayName = "Mia", Email = "mia@hivep.dev", Role = UserRole.Developer, Status = PresenceStatus.Online };
        _users[PriyaUserId] = new User { Id = PriyaUserId, Username = "priya", DisplayName = "Priya", Email = "priya@hivep.dev", Role = UserRole.BusinessAnalyst, Status = PresenceStatus.Online };
        _users[SarahUserId] = new User { Id = SarahUserId, Username = "sarah", DisplayName = "Sarah", Email = "sarah@hivep.dev", Role = UserRole.Sales, Status = PresenceStatus.Away };
        _users[KasunUserId] = new User { Id = KasunUserId, Username = "kasun", DisplayName = "Kasun", Email = "kasun@hivep.dev", Role = UserRole.Admin, Status = PresenceStatus.Online };

        var bobChat = CreateChatInternal(ChatType.Direct, "BOB (AI Chat Agent)", JakeUserId, new[] { BobUserId }, 1);
        var geminiChat = CreateChatInternal(ChatType.Direct, "Gemini (AI Agent)", JakeUserId, new[] { GeminiUserId }, 4);
        var groupChat = CreateChatInternal(ChatType.Group, "Atlas 2.0 (#atlas-launch)", PriyaUserId, new[] { JakeUserId, MiaUserId, SarahUserId }, 2);
        CreateChatInternal(ChatType.Direct, "Priya & Jake", PriyaUserId, new[] { JakeUserId }, 3);

        AddMessageInternal(bobChat.Id, BobUserId, "Hi Jake! I am BOB. Ask me to create, update, or list tasks—or attach an image or document for analysis.");
        AddMessageInternal(geminiChat.Id, GeminiUserId, "Hi Jake! I am Gemini. Ask me anything or attach an image or PDF and I will reply directly.");
        AddMessageInternal(groupChat.Id, PriyaUserId, "Team, let's finalize the Atlas 2.0 auth fixes and pricing before Dec 10.");
        AddMessageInternal(groupChat.Id, BobUserId, "BOB: Context loaded for Atlas 2.0. Ready to analyse any attached specs or screenshots.");

        _tasks.AddRange(new[]
        {
            new ProjectTask { Id = 1, Title = "Fix the last two auth bugs", Status = TaskWorkflowStatus.InProgress, Priority = TaskPriority.High, AssigneeId = JakeUserId, StartDay = 1, DurationDays = 5, EstimatedHours = 22 },
            new ProjectTask { Id = 2, Title = "API rate-limit & load test", Status = TaskWorkflowStatus.Open, Priority = TaskPriority.High, AssigneeId = JakeUserId, StartDay = 3, DurationDays = 4, EstimatedHours = 20 },
            new ProjectTask { Id = 3, Title = "Finish screens before launch", Status = TaskWorkflowStatus.Open, Priority = TaskPriority.Normal, AssigneeId = MiaUserId, StartDay = 2, DurationDays = 4, EstimatedHours = 16 },
            new ProjectTask { Id = 4, Title = "Confirm the launch date", Status = TaskWorkflowStatus.InProgress, Priority = TaskPriority.Normal, AssigneeId = PriyaUserId, StartDay = 4, DurationDays = 5, EstimatedHours = 14 },
            new ProjectTask { Id = 5, Title = "Lock the pricing page", Status = TaskWorkflowStatus.Done, Priority = TaskPriority.Normal, AssigneeId = SarahUserId, StartDay = 1, DurationDays = 2, EstimatedHours = 8 },
        });

        _agents.AddRange(new[]
        {
            new AgentDefinition { Id = 1, Name = "BOB", AgentType = "System Agent", OwnerName = "Kasun", Description = "Create/update/query tasks and analyse attached images & documents in chat.", Provider = "AFISOL AI", EndpointUrl = "https://api.afisol.internal/agents/bob", IsEnabled = true },
            new AgentDefinition { Id = 2, Name = "Gemini", AgentType = "External AI Agent", OwnerName = "Kasun", Description = "Google Gemini multimodal AI chat agent for Q&A, images, PDFs, and tasks.", Provider = "Google Gemini", EndpointUrl = "https://generativelanguage.googleapis.com/v1beta/models/gemini-flash-lite-latest:generateContent", IsEnabled = true },
            new AgentDefinition { Id = 3, Name = "Business Analyst Agent", AgentType = "System Agent", OwnerName = "Kasun", Description = "Break down requirements into clear tasks and assign them to developers.", Provider = "AFISOL AI", EndpointUrl = "https://api.afisol.internal/agents/ba", IsEnabled = true },
            new AgentDefinition { Id = 4, Name = "Sales Agent", AgentType = "System Agent", OwnerName = "Kasun", Description = "Log client questions, link them to engineering tasks, and alert on task completion.", Provider = "AFISOL AI", EndpointUrl = "https://api.afisol.internal/agents/sales", IsEnabled = true },
            new AgentDefinition { Id = 5, Name = "Reporting Agent", AgentType = "System Agent", OwnerName = "Kasun", Description = "Summarize sprint progress, open questions, and update the Atlas 2.0 Launch Plan artifact.", Provider = "AFISOL AI", EndpointUrl = "https://api.afisol.internal/agents/reporting", IsEnabled = true },
        });

        var envGeminiKey = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
        _keys.AddRange(new[]
        {
            new AgentAccessKey { Id = 1, AgentId = _agents[1].Id, AgentName = "Gemini", AgentDescription = _agents[1].Description, KeyName = "Gemini API Key", TokenPreview = string.IsNullOrWhiteSpace(envGeminiKey) ? "env:GEMINI_API_KEY (unset)" : $"{envGeminiKey[..Math.Min(6, envGeminiKey.Length)]}...", SecretKey = envGeminiKey, CreatedAt = DateTime.Now.ToString("MM/dd/yyyy, hh:mm tt"), ExpiresAt = "01/25/2027", Status = "Active" },
            new AgentAccessKey { Id = 2, AgentId = _agents[4].Id, AgentName = "Reporting Agent", AgentDescription = _agents[4].Description, KeyName = "Milestone Auto-Sync Service", TokenPreview = "ak_live_3f88kL9w...", CreatedAt = "11/14/2026, 02:02 AM", ExpiresAt = "01/23/2027", Status = "Active" },
            new AgentAccessKey { Id = 3, AgentId = _agents[3].Id, AgentName = "Sales Agent", AgentDescription = _agents[3].Description, KeyName = "Sales CRM Connector", TokenPreview = "ak_live_E5dsAJYX...", CreatedAt = "11/24/2026, 02:16 AM", ExpiresAt = "01/22/2027", Status = "Active" },
            new AgentAccessKey { Id = 4, AgentId = _agents[2].Id, AgentName = "Business Analyst Agent", AgentDescription = _agents[2].Description, KeyName = "BA Spec Sync Key", TokenPreview = "ak_live_VGNwSILv...", CreatedAt = "11/25/2026, 05:35 PM", ExpiresAt = "01/25/2027", Status = "Active" },
        });

        var nowText = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'");
        _mcpTools.AddRange(new[]
        {
            new McpToolDefinition { Id = 1, ToolName = "create_task", SourceType = "Built-in ERP", SourceName = "Built-in ERP", ModuleKey = "tasks", RequiredCapability = "create", ApprovalPolicy = "Auto-Execute if Scoped", InputSchemaJson = "{\"type\":\"object\",\"properties\":{\"title\":{\"type\":\"string\"},\"priority\":{\"type\":\"string\"},\"assignee_name\":{\"type\":\"string\"}},\"required\":[\"title\"]}", Description = "Create a new ERP task with assignee, priority, and due date", IsSystemTool = true, Enabled = true, CreatedAt = nowText, UpdatedAt = nowText },
            new McpToolDefinition { Id = 2, ToolName = "update_task", SourceType = "Built-in ERP", SourceName = "Built-in ERP", ModuleKey = "tasks", RequiredCapability = "update", ApprovalPolicy = "Auto-Execute if Scoped", InputSchemaJson = "{\"type\":\"object\",\"properties\":{\"task_title\":{\"type\":\"string\"},\"status\":{\"type\":\"string\"}},\"required\":[\"task_title\"]}", Description = "Update task status or assignee", IsSystemTool = true, Enabled = true, CreatedAt = nowText, UpdatedAt = nowText },
            new McpToolDefinition { Id = 3, ToolName = "delete_task", SourceType = "Built-in ERP", SourceName = "Built-in ERP", ModuleKey = "tasks", RequiredCapability = "update", ApprovalPolicy = "Require User Confirmation in Chat", InputSchemaJson = "{\"type\":\"object\",\"properties\":{\"task_title\":{\"type\":\"string\"}},\"required\":[\"task_title\"]}", Description = "Delete an existing ERP project task by title", IsSystemTool = true, Enabled = true, CreatedAt = nowText, UpdatedAt = nowText },
            new McpToolDefinition { Id = 4, ToolName = "send_message", SourceType = "Built-in ERP", SourceName = "Built-in ERP", ModuleKey = "chat_files", RequiredCapability = "executeTools", ApprovalPolicy = "Auto-Execute if Scoped", InputSchemaJson = "{\"type\":\"object\",\"properties\":{\"recipient_name\":{\"type\":\"string\"},\"message\":{\"type\":\"string\"}},\"required\":[\"recipient_name\",\"message\"]}", Description = "Send a direct chat message to a team member or agent", IsSystemTool = true, Enabled = true, CreatedAt = nowText, UpdatedAt = nowText },
            new McpToolDefinition { Id = 5, ToolName = "optimize_workload", SourceType = "Built-in ERP", SourceName = "Built-in ERP", ModuleKey = "tasks", RequiredCapability = "executeTools", ApprovalPolicy = "Auto-Execute if Scoped", InputSchemaJson = "{\"type\":\"object\",\"properties\":{\"department\":{\"type\":\"string\"}}}", Description = "Rebalance overdue and high-load employee task assignments", IsSystemTool = true, Enabled = true, CreatedAt = nowText, UpdatedAt = nowText },
            new McpToolDefinition { Id = 6, ToolName = "read_attachment", SourceType = "Built-in ERP", SourceName = "Built-in ERP", ModuleKey = "chat_files", RequiredCapability = "accessFiles", ApprovalPolicy = "Read-Only Safe", InputSchemaJson = "{\"type\":\"object\",\"properties\":{\"attachmentId\":{\"type\":\"string\"}},\"required\":[\"attachmentId\"]}", Description = "Analyze attached PDF, image, or document files in chat", IsSystemTool = true, Enabled = true, CreatedAt = nowText, UpdatedAt = nowText },
        });
        _toolBindings[1] = new HashSet<int> { 1, 2, 3 };
        _toolBindings[2] = new HashSet<int> { 1, 2 };
        _toolBindings[3] = new HashSet<int> { 1 };
        _toolBindings[4] = new HashSet<int> { 1, 2 };
        _toolBindings[5] = new HashSet<int> { 1, 3 };
        _toolBindings[6] = new HashSet<int> { 1, 2 };
    }

    public Task<User?> GetUserAsync(int userId, CancellationToken ct = default)
        => Task.FromResult(_users.TryGetValue(userId, out var u) ? u : null);

    public Task<User?> GetUserByEmailAsync(string email, CancellationToken ct = default)
        => Task.FromResult(_users.Values.FirstOrDefault(u => u.Email.Equals(email, StringComparison.OrdinalIgnoreCase)));

    public Task<IReadOnlyList<User>> SearchUsersAsync(string query, CancellationToken ct = default)
    {
        var q = query.Trim();
        var list = _users.Values
            .Where(u => string.IsNullOrEmpty(q) || u.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase) || u.Email.Contains(q, StringComparison.OrdinalIgnoreCase))
            .OrderBy(u => u.DisplayName)
            .ToList();
        return Task.FromResult<IReadOnlyList<User>>(list);
    }

    public Task<User> GetDefaultAgentUserAsync(CancellationToken ct = default)
        => Task.FromResult(_users[BobUserId]);

    public Task<User?> GetAgentUserByKindAsync(AgentKind kind, CancellationToken ct = default)
        => Task.FromResult(_users.Values.FirstOrDefault(u => u.IsAgent && u.AgentKind == kind));

    public Task<IReadOnlyList<User>> GetChatMembersAsync(int chatId, CancellationToken ct = default)
    {
        lock (_lock)
        {
            var ids = _members.Where(m => m.ChatId == chatId).Select(m => m.UserId).ToHashSet();
            var list = _users.Values.Where(u => ids.Contains(u.Id)).ToList();
            return Task.FromResult<IReadOnlyList<User>>(list);
        }
    }

    public Task<IReadOnlyList<Chat>> GetUserChatsAsync(int userId, CancellationToken ct = default)
    {
        lock (_lock)
        {
            var chatIds = _members.Where(m => m.UserId == userId).Select(m => m.ChatId).ToHashSet();
            var list = _chats.Values.Where(c => chatIds.Contains(c.Id)).OrderByDescending(c => c.UpdatedAt).ToList();
            return Task.FromResult<IReadOnlyList<Chat>>(list);
        }
    }

    public Task<Chat?> GetChatAsync(int chatId, CancellationToken ct = default)
    {
        lock (_lock)
        {
            if (!_chats.TryGetValue(chatId, out var chat)) return Task.FromResult<Chat?>(null);
            chat.Members = _members.Where(m => m.ChatId == chatId).ToList();
            return Task.FromResult<Chat?>(chat);
        }
    }

    public Task<Chat> CreateChatAsync(ChatType type, string name, int creatorId, IEnumerable<int> memberIds, CancellationToken ct = default)
        => Task.FromResult(CreateChatInternal(type, name, creatorId, memberIds));

    private Chat CreateChatInternal(ChatType type, string name, int creatorId, IEnumerable<int> memberIds, int? fixedId = null)
    {
        var distinctOthers = memberIds.Where(id => id != creatorId).Distinct().ToList();
        lock (_lock)
        {
            if (fixedId is null && type == ChatType.Direct && distinctOthers.Count == 1)
            {
                var targetId = distinctOthers[0];
                var existing = _chats.Values.FirstOrDefault(c =>
                {
                    if (c.Type != ChatType.Direct) return false;
                    var mems = _members.Where(m => m.ChatId == c.Id).Select(m => m.UserId).ToHashSet();
                    return mems.Count == 2 && mems.Contains(creatorId) && mems.Contains(targetId);
                });
                if (existing is not null) return existing;
            }

            var id = fixedId ?? Interlocked.Increment(ref _nextChatId);
            var chat = new Chat { Id = id, Type = type, Name = name };
            _chats[chat.Id] = chat;
            _sequences[chat.Id] = 0;

            _members.Add(new ChatMember { ChatId = chat.Id, UserId = creatorId, Role = ChatMemberRole.Owner });
            foreach (var uid in distinctOthers)
            {
                _members.Add(new ChatMember { ChatId = chat.Id, UserId = uid, Role = ChatMemberRole.Member });
            }
            return chat;
        }
    }

    public Task AddMemberAsync(int chatId, int userId, CancellationToken ct = default)
    {
        lock (_lock)
        {
            if (!_members.Any(m => m.ChatId == chatId && m.UserId == userId))
                _members.Add(new ChatMember { ChatId = chatId, UserId = userId, Role = ChatMemberRole.Member });
        }
        return Task.CompletedTask;
    }

    public Task<bool> IsMemberAsync(int chatId, int userId, CancellationToken ct = default)
    {
        lock (_lock)
        {
            return Task.FromResult(_members.Any(m => m.ChatId == chatId && m.UserId == userId));
        }
    }

    public Task ClearChatMessagesAsync(int chatId, CancellationToken ct = default)
    {
        lock (_lock) { _messages.RemoveAll(m => m.ChatId == chatId); }
        return Task.CompletedTask;
    }

    public Task DeleteChatAsync(int chatId, CancellationToken ct = default)
    {
        lock (_lock)
        {
            _messages.RemoveAll(m => m.ChatId == chatId);
            _members.RemoveAll(m => m.ChatId == chatId);
            _chats.TryRemove(chatId, out _);
        }
        return Task.CompletedTask;
    }

    public Task<Message> AddMessageAsync(int chatId, int senderId, string content, int? replyToId = null, MessageType type = MessageType.Text, string? forwardedFrom = null, CancellationToken ct = default)
        => Task.FromResult(AddMessageInternal(chatId, senderId, content, replyToId, type, forwardedFrom));

    private Message AddMessageInternal(int chatId, int senderId, string content, int? replyToId = null, MessageType type = MessageType.Text, string? forwardedFrom = null)
    {
        lock (_lock)
        {
            var seq = _sequences.AddOrUpdate(chatId, 1, (_, prev) => prev + 1);
            var msg = new Message
            {
                Id = Interlocked.Increment(ref _nextMessageId),
                ChatId = chatId,
                SenderId = senderId,
                Type = type,
                Content = content,
                ReplyToMessageId = replyToId,
                ForwardedFrom = forwardedFrom,
                Sequence = seq,
                Status = MessageDeliveryStatus.Sent
            };
            _messages.Add(msg);
            if (_chats.TryGetValue(chatId, out var chat))
            {
                chat.LastMessageId = msg.Id;
                chat.UpdatedAt = msg.CreatedAt;
            }
            return msg;
        }
    }

    public Task<bool?> ToggleStarMessageAsync(int chatId, int messageId, CancellationToken ct = default)
    {
        lock (_lock)
        {
            var msg = _messages.FirstOrDefault(m => m.ChatId == chatId && m.Id == messageId && m.DeletedAt == null);
            if (msg is null) return Task.FromResult<bool?>(null);
            msg.IsStarred = !msg.IsStarred;
            return Task.FromResult<bool?>(msg.IsStarred);
        }
    }

    public Task<IReadOnlyList<ReactionSummaryDto>?> ToggleReactionAsync(int chatId, int messageId, int userId, string emoji, CancellationToken ct = default)
    {
        lock (_lock)
        {
            var msg = _messages.FirstOrDefault(m => m.ChatId == chatId && m.Id == messageId && m.DeletedAt == null);
            if (msg is null) return Task.FromResult<IReadOnlyList<ReactionSummaryDto>?>(null);
            var trimmed = emoji.Trim();
            if (string.IsNullOrEmpty(trimmed) || trimmed.Length > 16) return Task.FromResult<IReadOnlyList<ReactionSummaryDto>?>(null);

            var existing = _reactions.FirstOrDefault(r => r.MessageId == messageId && r.UserId == userId && r.Emoji == trimmed);
            if (existing is not null)
                _reactions.Remove(existing);
            else
                _reactions.Add(new MessageReaction { Id = Interlocked.Increment(ref _nextReactionId), MessageId = messageId, UserId = userId, Emoji = trimmed });

            return Task.FromResult<IReadOnlyList<ReactionSummaryDto>?>(GroupReactions(messageId));
        }
    }

    private List<ReactionSummaryDto> GroupReactions(int messageId)
        => _reactions
            .Where(r => r.MessageId == messageId)
            .GroupBy(r => r.Emoji)
            .Select(g => new ReactionSummaryDto(
                g.Key,
                g.Count(),
                g.Select(r => r.UserId).ToList(),
                g.Select(r => _users.TryGetValue(r.UserId, out var u) ? u.DisplayName : "User").ToList()))
            .ToList();

    public Task<bool> DeleteMessageAsync(int chatId, int messageId, CancellationToken ct = default)
    {
        lock (_lock)
        {
            var msg = _messages.FirstOrDefault(m => m.ChatId == chatId && m.Id == messageId && m.DeletedAt == null);
            if (msg is null) return Task.FromResult(false);
            msg.DeletedAt = DateTimeOffset.UtcNow;
            return Task.FromResult(true);
        }
    }

    public Task<Attachment> AddAttachmentAsync(int messageId, string fileName, string contentType, long sizeBytes, string storageUrl, CancellationToken ct = default)
    {
        var att = new Attachment
        {
            Id = Interlocked.Increment(ref _nextAttachmentId),
            MessageId = messageId,
            FileName = fileName,
            ContentType = contentType,
            SizeBytes = sizeBytes,
            StorageUrl = storageUrl,
            ScanStatus = ScanStatus.Clean
        };
        lock (_lock) { _attachments.Add(att); }
        return Task.FromResult(att);
    }

    public Task<Attachment?> GetAttachmentAsync(int attachmentId, CancellationToken ct = default)
    {
        lock (_lock) { return Task.FromResult(_attachments.FirstOrDefault(a => a.Id == attachmentId)); }
    }

    public Task<int?> GetChatIdForAttachmentAsync(int attachmentId, CancellationToken ct = default)
    {
        lock (_lock)
        {
            var att = _attachments.FirstOrDefault(a => a.Id == attachmentId);
            if (att is null) return Task.FromResult<int?>(null);
            var msg = _messages.FirstOrDefault(m => m.Id == att.MessageId && m.DeletedAt == null);
            return Task.FromResult(msg?.ChatId);
        }
    }

    public Task<DocumentAnalysis> AddAnalysisAsync(int messageId, DocumentUnderstanding understanding, CancellationToken ct = default)
    {
        var analysis = new DocumentAnalysis
        {
            Id = Interlocked.Increment(ref _nextAnalysisId),
            MessageId = messageId,
            Summary = understanding.Summary,
            DetailedAnalysis = understanding.DetailedAnalysis,
            KeyPoints = understanding.KeyPoints.ToList(),
            SuggestedActions = understanding.SuggestedActions.ToList()
        };
        lock (_lock) { _analyses.Add(analysis); }
        return Task.FromResult(analysis);
    }

    public Task<DocumentAnalysis?> GetAnalysisForMessageAsync(int messageId, CancellationToken ct = default)
    {
        lock (_lock) { return Task.FromResult(_analyses.FirstOrDefault(a => a.MessageId == messageId)); }
    }

    public Task<MessageDto?> GetMessageDtoAsync(int messageId, CancellationToken ct = default)
    {
        lock (_lock)
        {
            var msg = _messages.FirstOrDefault(m => m.Id == messageId && m.DeletedAt == null);
            return Task.FromResult(msg is null ? null : ToDto(msg));
        }
    }

    public Task<IReadOnlyList<MessageDto>> GetMessagesAsync(int chatId, long? beforeSequence = null, int limit = 50, CancellationToken ct = default)
    {
        lock (_lock)
        {
            var query = _messages
                .Where(m => m.ChatId == chatId && m.DeletedAt == null && (!beforeSequence.HasValue || m.Sequence < beforeSequence.Value))
                .OrderByDescending(m => m.Sequence)
                .Take(limit)
                .OrderBy(m => m.Sequence)
                .Select(ToDto)
                .ToList();
            return Task.FromResult<IReadOnlyList<MessageDto>>(query);
        }
    }

    public Task<IReadOnlyList<MessageDto>> GetMessagesAfterSequenceAsync(int chatId, long lastKnownSequence, CancellationToken ct = default)
    {
        lock (_lock)
        {
            var list = _messages
                .Where(m => m.ChatId == chatId && m.DeletedAt == null && m.Sequence > lastKnownSequence)
                .OrderBy(m => m.Sequence)
                .Select(ToDto)
                .ToList();
            return Task.FromResult<IReadOnlyList<MessageDto>>(list);
        }
    }

    private MessageDto ToDto(Message m)
    {
        var sender = _users.TryGetValue(m.SenderId, out var u) ? u : _users[BobUserId];
        var atts = _attachments
            .Where(a => a.MessageId == m.Id)
            .Select(a => new AttachmentDto(a.Id, a.FileName, a.ContentType, a.SizeBytes, $"/api/attachments/{a.Id}"))
            .ToList();

        string? replyToText = null;
        if (m.ReplyToMessageId.HasValue)
        {
            var parent = _messages.FirstOrDefault(x => x.Id == m.ReplyToMessageId.Value && x.ChatId == m.ChatId && x.DeletedAt == null);
            if (parent is not null)
            {
                var pSender = _users.TryGetValue(parent.SenderId, out var pu) ? pu.DisplayName : "User";
                var pAtts = _attachments.Where(a => a.MessageId == parent.Id).ToList();
                var pSummary = pAtts.Count > 0
                    ? $"[{(pAtts.Any(a => a.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)) ? "Image" : "File")}: {string.Join(", ", pAtts.Select(a => a.FileName))}] {parent.Content}"
                    : parent.Content;
                replyToText = $"{pSender}: {(pSummary.Length > 120 ? pSummary[..120] + "..." : pSummary)}";
            }
        }

        var reactions = GroupReactions(m.Id);
        return new MessageDto(
            m.Id, m.ChatId, m.SenderId, sender.DisplayName, sender.IsAgent,
            m.Type, m.Content, m.Sequence, m.Status, m.CreatedAt,
            m.ReplyToMessageId, replyToText, m.ForwardedFrom, m.IsStarred,
            atts.Count > 0 ? atts : null,
            reactions.Count > 0 ? reactions : null);
    }

    // ITaskStore
    public Task<IReadOnlyList<ProjectTask>> GetTasksAsync(CancellationToken ct = default)
    {
        lock (_lock) { return Task.FromResult<IReadOnlyList<ProjectTask>>(_tasks.ToList()); }
    }

    public Task<ProjectTask> CreateTaskAsync(string title, TaskPriority priority, int? assigneeId, int startDay, int durationDays, int estimatedHours, int? sourceMessageId = null, CancellationToken ct = default)
    {
        var task = new ProjectTask
        {
            Id = Interlocked.Increment(ref _nextTaskId),
            Title = title,
            Priority = priority,
            AssigneeId = assigneeId,
            StartDay = startDay,
            DurationDays = durationDays,
            EstimatedHours = estimatedHours,
            SourceMessageId = sourceMessageId
        };
        lock (_lock) { _tasks.Insert(0, task); }
        return Task.FromResult(task);
    }

    public Task<ProjectTask?> UpdateTaskAsync(int taskId, TaskWorkflowStatus? status, int? assigneeId, int? startDay, int? durationDays, CancellationToken ct = default)
    {
        lock (_lock)
        {
            var task = _tasks.FirstOrDefault(t => t.Id == taskId);
            if (task == null) return Task.FromResult<ProjectTask?>(null);
            if (status.HasValue) task.Status = status.Value;
            if (assigneeId.HasValue) task.AssigneeId = assigneeId.Value;
            if (startDay.HasValue) task.StartDay = startDay.Value;
            if (durationDays.HasValue) task.DurationDays = durationDays.Value;
            return Task.FromResult<ProjectTask?>(task);
        }
    }

    public Task<bool> DeleteTaskAsync(int taskId, CancellationToken ct = default)
    {
        lock (_lock)
        {
            var removed = _tasks.RemoveAll(t => t.Id == taskId);
            return Task.FromResult(removed > 0);
        }
    }

    public Task<(IReadOnlyList<string> Changes, string Summary)> OptimizeWorkloadAsync(CancellationToken ct = default)
    {
        lock (_lock)
        {
            var devs = _users.Values.Where(u => u.Role == UserRole.Developer && !u.IsAgent).ToList();
            var hours = devs.ToDictionary(d => d.Id, d => _tasks.Where(t => t.AssigneeId == d.Id && t.Status != TaskWorkflowStatus.Done).Sum(t => t.EstimatedHours));
            var changes = new List<string>();

            foreach (var dev in devs)
            {
                if (hours[dev.Id] > 40)
                {
                    var movable = _tasks.FirstOrDefault(t => t.AssigneeId == dev.Id && t.Status == TaskWorkflowStatus.Open);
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

            var summary = changes.Count > 0
                ? $"AI Optimizer balanced workload: {string.Join("; ", changes)}."
                : "All developers are within 40h/week capacity.";
            return Task.FromResult<(IReadOnlyList<string>, string)>((changes, summary));
        }
    }

    // IAgentStore
    public Task<IReadOnlyList<AgentDefinition>> GetAgentsAsync(CancellationToken ct = default)
    {
        lock (_lock) { return Task.FromResult<IReadOnlyList<AgentDefinition>>(_agents.ToList()); }
    }

    public Task<AgentDefinition> UpsertAgentAsync(AgentDefinition agent, CancellationToken ct = default)
    {
        lock (_lock)
        {
            if (agent.Id == 0) agent.Id = Interlocked.Increment(ref _nextAgentId);
            var idx = _agents.FindIndex(a => a.Id == agent.Id);
            if (idx >= 0) _agents[idx] = agent;
            else _agents.Add(agent);
        }
        return Task.FromResult(agent);
    }

    public Task DeleteAgentAsync(int id, CancellationToken ct = default)
    {
        lock (_lock) { _agents.RemoveAll(a => a.Id == id); }
        return Task.CompletedTask;
    }

    // IAccessKeyStore
    public Task<IReadOnlyList<AgentAccessKey>> GetAccessKeysAsync(CancellationToken ct = default)
    {
        lock (_lock) { return Task.FromResult<IReadOnlyList<AgentAccessKey>>(_keys.ToList()); }
    }

    public Task<AgentAccessKey> CreateAccessKeyAsync(int agentId, string keyName, string expiresAt, string? secretKey = null, CancellationToken ct = default)
    {
        lock (_lock)
        {
            var agent = _agents.FirstOrDefault(a => a.Id == agentId);
            var trimmedSecret = string.IsNullOrWhiteSpace(secretKey) ? null : secretKey.Trim();
            var preview = trimmedSecret is not null
                ? (trimmedSecret.Length > 11 ? $"{trimmedSecret[..11]}..." : trimmedSecret)
                : $"ak_live_{Guid.NewGuid().ToString("N")[..8]}...";
            var key = new AgentAccessKey
            {
                Id = Interlocked.Increment(ref _nextKeyId),
                AgentId = agentId,
                AgentName = agent?.Name ?? "AI Agent",
                AgentDescription = agent?.Description ?? "",
                KeyName = keyName,
                TokenPreview = preview,
                SecretKey = trimmedSecret,
                CreatedAt = DateTime.Now.ToString("MM/dd/yyyy, hh:mm tt"),
                ExpiresAt = expiresAt,
                Status = "Active"
            };
            _keys.Insert(0, key);
            return Task.FromResult(key);
        }
    }

    public Task<AgentAccessKey?> UpdateAccessKeyAsync(int id, int agentId, string keyName, string expiresAt, string status, string? secretKey = null, CancellationToken ct = default)
    {
        lock (_lock)
        {
            var existing = _keys.FirstOrDefault(x => x.Id == id);
            if (existing is null) return Task.FromResult<AgentAccessKey?>(null);

            var agent = _agents.FirstOrDefault(a => a.Id == agentId);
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
            return Task.FromResult<AgentAccessKey?>(existing);
        }
    }

    public Task<string?> GetActiveSecretForAgentAsync(string agentName, CancellationToken ct = default)
    {
        lock (_lock)
        {
            var match = _keys.FirstOrDefault(k =>
                k.Status == "Active" &&
                k.AgentName.Equals(agentName, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(k.SecretKey));
            return Task.FromResult(match?.SecretKey);
        }
    }

    public Task<AccessKeySecretRecord?> GetAccessKeySecretRecordAsync(int keyId, CancellationToken ct = default)
    {
        lock (_lock)
        {
            var match = _keys.FirstOrDefault(k => k.Id == keyId);
            if (match is null) return Task.FromResult<AccessKeySecretRecord?>(null);
            return Task.FromResult<AccessKeySecretRecord?>(new AccessKeySecretRecord(
                match.Id,
                match.AgentId,
                match.AgentName,
                match.SecretKey,
                match.ExpiresAt,
                match.Status));
        }
    }

    public Task<IReadOnlyList<AccessKeySecretRecord>> GetActiveAccessKeySecretsAsync(CancellationToken ct = default)
    {
        lock (_lock)
        {
            var list = _keys
                .Where(k => string.Equals(k.Status, "Active", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(k.SecretKey))
                .Select(k => new AccessKeySecretRecord(k.Id, k.AgentId, k.AgentName, k.SecretKey, k.ExpiresAt, k.Status))
                .ToList();
            return Task.FromResult<IReadOnlyList<AccessKeySecretRecord>>(list);
        }
    }

    public Task<bool> RevokeAccessKeyAsync(int id, CancellationToken ct = default)
    {
        lock (_lock)
        {
            var k = _keys.FirstOrDefault(x => x.Id == id);
            if (k is null) return Task.FromResult(false);
            k.Status = "Revoked";
            return Task.FromResult(true);
        }
    }

    public Task<bool> DeleteAccessKeyAsync(int id, CancellationToken ct = default)
    {
        lock (_lock)
        {
            var removed = _keys.RemoveAll(k => k.Id == id);
            return Task.FromResult(removed > 0);
        }
    }

    // IMcpToolStore
    public Task<IReadOnlyList<McpServerDefinition>> GetMcpServersAsync(CancellationToken ct = default)
    {
        lock (_lock)
        {
            var list = _mcpServers.Select(s =>
            {
                var key = s.AccessKeyId.HasValue ? _keys.FirstOrDefault(k => k.Id == s.AccessKeyId.Value) : null;
                return new McpServerDefinition
                {
                    Id = s.Id,
                    Name = s.Name,
                    Transport = s.Transport,
                    EndpointOrCommand = s.EndpointOrCommand,
                    AccessKeyId = s.AccessKeyId,
                    AccessKeyName = key?.KeyName ?? (string.IsNullOrWhiteSpace(s.AccessKeyName) ? "None" : s.AccessKeyName),
                    DefaultModule = s.DefaultModule,
                    TimeoutSeconds = s.TimeoutSeconds,
                    Status = s.Status,
                    HealthStatus = s.HealthStatus,
                    LastSyncedAt = s.LastSyncedAt,
                    Description = s.Description,
                    AllowedAgentsCsv = s.AllowedAgentsCsv,
                    ToolCount = _mcpTools.Count(t => t.ServerId == s.Id),
                    CreatedAt = s.CreatedAt,
                    UpdatedAt = s.UpdatedAt
                };
            }).OrderByDescending(s => s.Id).ToList();
            return Task.FromResult<IReadOnlyList<McpServerDefinition>>(list);
        }
    }

    public Task<McpServerDefinition?> UpsertMcpServerAsync(McpServerDefinition server, CancellationToken ct = default)
    {
        lock (_lock)
        {
            var now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'");
            var key = server.AccessKeyId.HasValue ? _keys.FirstOrDefault(k => k.Id == server.AccessKeyId.Value) : null;
            if (server.Id <= 0)
            {
                var created = new McpServerDefinition
                {
                    Id = Interlocked.Increment(ref _nextMcpServerId),
                    Name = server.Name,
                    Transport = server.Transport,
                    EndpointOrCommand = server.EndpointOrCommand,
                    AccessKeyId = server.AccessKeyId,
                    AccessKeyName = key?.KeyName ?? "None",
                    DefaultModule = server.DefaultModule,
                    TimeoutSeconds = server.TimeoutSeconds,
                    Status = server.Status,
                    HealthStatus = string.IsNullOrWhiteSpace(server.HealthStatus) ? "Not verified" : server.HealthStatus,
                    LastSyncedAt = server.LastSyncedAt,
                    Description = server.Description,
                    AllowedAgentsCsv = server.AllowedAgentsCsv,
                    ToolCount = 0,
                    CreatedAt = now,
                    UpdatedAt = now
                };
                _mcpServers.Add(created);
                return Task.FromResult<McpServerDefinition?>(created);
            }

            var existing = _mcpServers.FirstOrDefault(x => x.Id == server.Id);
            if (existing is null) return Task.FromResult<McpServerDefinition?>(null);

            existing.Name = server.Name;
            existing.Transport = server.Transport;
            existing.EndpointOrCommand = server.EndpointOrCommand;
            existing.AccessKeyId = server.AccessKeyId;
            existing.AccessKeyName = key?.KeyName ?? "None";
            existing.DefaultModule = server.DefaultModule;
            existing.TimeoutSeconds = server.TimeoutSeconds;
            existing.Status = server.Status;
            existing.Description = server.Description;
            existing.AllowedAgentsCsv = server.AllowedAgentsCsv;
            existing.UpdatedAt = now;
            existing.ToolCount = _mcpTools.Count(t => t.ServerId == existing.Id);
            return Task.FromResult<McpServerDefinition?>(existing);
        }
    }

    public Task<bool> UpdateMcpServerHealthAsync(int id, string status, string healthStatus, string lastSyncedAt, CancellationToken ct = default)
    {
        lock (_lock)
        {
            var existing = _mcpServers.FirstOrDefault(x => x.Id == id);
            if (existing is null) return Task.FromResult(false);
            existing.Status = status;
            existing.HealthStatus = healthStatus;
            existing.LastSyncedAt = lastSyncedAt;
            existing.UpdatedAt = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'");
            return Task.FromResult(true);
        }
    }

    public Task<bool> DeleteMcpServerAsync(int id, CancellationToken ct = default)
    {
        lock (_lock)
        {
            var removedToolIds = _mcpTools.Where(t => t.ServerId == id).Select(t => t.Id).ToList();
            foreach (var tid in removedToolIds) _toolBindings.Remove(tid);
            _mcpTools.RemoveAll(t => t.ServerId == id);
            return Task.FromResult(_mcpServers.RemoveAll(s => s.Id == id) > 0);
        }
    }

    public Task<IReadOnlyList<McpToolDefinition>> GetMcpToolsAsync(CancellationToken ct = default)
    {
        lock (_lock)
        {
            var list = _mcpTools.Select(t =>
            {
                var agentNames = _toolBindings.TryGetValue(t.Id, out var ids)
                    ? _agents.Where(a => ids.Contains(a.Id)).OrderBy(a => a.Name).Select(a => a.Name).ToList()
                    : new List<string>();
                var server = t.ServerId.HasValue ? _mcpServers.FirstOrDefault(s => s.Id == t.ServerId.Value) : null;
                return new McpToolDefinition
                {
                    Id = t.Id,
                    ServerId = t.ServerId,
                    ToolName = t.ToolName,
                    SourceType = t.SourceType,
                    SourceName = server?.Name ?? t.SourceName,
                    ModuleKey = t.ModuleKey,
                    RequiredCapability = t.RequiredCapability,
                    ApprovalPolicy = t.ApprovalPolicy,
                    InputSchemaJson = t.InputSchemaJson,
                    Description = t.Description,
                    IsSystemTool = t.IsSystemTool,
                    Enabled = t.Enabled,
                    AssignedAgentsCsv = string.Join(", ", agentNames),
                    CreatedAt = t.CreatedAt,
                    UpdatedAt = t.UpdatedAt
                };
            }).OrderBy(t => t.IsSystemTool ? 0 : 1).ThenBy(t => t.ToolName).ToList();
            return Task.FromResult<IReadOnlyList<McpToolDefinition>>(list);
        }
    }

    public Task<McpToolDefinition?> UpsertMcpToolAsync(McpToolDefinition tool, CancellationToken ct = default)
    {
        lock (_lock)
        {
            var now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'");
            var server = tool.ServerId.HasValue ? _mcpServers.FirstOrDefault(s => s.Id == tool.ServerId.Value) : null;
            if (tool.Id <= 0)
            {
                var created = new McpToolDefinition
                {
                    Id = Interlocked.Increment(ref _nextMcpToolId),
                    ServerId = tool.ServerId,
                    ToolName = tool.ToolName,
                    SourceType = tool.SourceType,
                    SourceName = server?.Name ?? (string.IsNullOrWhiteSpace(tool.SourceName) ? tool.SourceType : tool.SourceName),
                    ModuleKey = tool.ModuleKey,
                    RequiredCapability = tool.RequiredCapability,
                    ApprovalPolicy = tool.ApprovalPolicy,
                    InputSchemaJson = tool.InputSchemaJson,
                    Description = tool.Description,
                    IsSystemTool = tool.IsSystemTool,
                    Enabled = tool.Enabled,
                    CreatedAt = now,
                    UpdatedAt = now
                };
                _mcpTools.Add(created);
                return Task.FromResult<McpToolDefinition?>(created);
            }

            var existing = _mcpTools.FirstOrDefault(t => t.Id == tool.Id);
            if (existing is null) return Task.FromResult<McpToolDefinition?>(null);

            existing.ServerId = existing.IsSystemTool ? null : tool.ServerId;
            existing.ToolName = existing.IsSystemTool ? existing.ToolName : tool.ToolName;
            existing.SourceType = existing.IsSystemTool ? "Built-in ERP" : tool.SourceType;
            existing.SourceName = existing.IsSystemTool ? "Built-in ERP" : (server?.Name ?? (string.IsNullOrWhiteSpace(tool.SourceName) ? tool.SourceType : tool.SourceName));
            existing.ModuleKey = tool.ModuleKey;
            existing.RequiredCapability = tool.RequiredCapability;
            existing.ApprovalPolicy = tool.ApprovalPolicy;
            existing.InputSchemaJson = tool.InputSchemaJson;
            existing.Description = tool.Description;
            existing.Enabled = tool.Enabled;
            existing.UpdatedAt = now;
            return Task.FromResult<McpToolDefinition?>(existing);
        }
    }

    public Task SetToolAgentBindingsAsync(int toolId, IEnumerable<int> agentIds, CancellationToken ct = default)
    {
        lock (_lock)
        {
            _toolBindings[toolId] = agentIds.Where(id => id > 0).ToHashSet();
        }
        return Task.CompletedTask;
    }

    public Task<McpToolDefinition?> UpsertSyncedMcpToolAsync(
        int serverId,
        string sourceName,
        string toolName,
        string description,
        string inputSchemaJson,
        string defaultModule,
        string allowedAgentsCsv,
        CancellationToken ct = default)
    {
        lock (_lock)
        {
            var cleanToolName = toolName?.Trim() ?? string.Empty;
            if (serverId <= 0 || string.IsNullOrWhiteSpace(cleanToolName))
                return Task.FromResult<McpToolDefinition?>(null);

            var now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'");
            var server = _mcpServers.FirstOrDefault(s => s.Id == serverId);
            var resolvedSourceName = !string.IsNullOrWhiteSpace(server?.Name)
                ? server!.Name
                : (!string.IsNullOrWhiteSpace(sourceName) ? sourceName.Trim() : "MCP Server");
            var schema = string.IsNullOrWhiteSpace(inputSchemaJson) ? "{}" : inputSchemaJson.Trim();
            var module = string.IsNullOrWhiteSpace(defaultModule) ? "tasks" : defaultModule.Trim();

            var existing = _mcpTools.FirstOrDefault(t =>
                t.ServerId == serverId &&
                string.Equals(t.ToolName, cleanToolName, StringComparison.OrdinalIgnoreCase));

            if (existing is not null)
            {
                existing.Description = description ?? string.Empty;
                existing.InputSchemaJson = schema;
                existing.SourceName = resolvedSourceName;
                existing.UpdatedAt = now;
            }
            else
            {
                existing = new McpToolDefinition
                {
                    Id = Interlocked.Increment(ref _nextMcpToolId),
                    ServerId = serverId,
                    ToolName = cleanToolName,
                    SourceType = "MCP Server",
                    SourceName = resolvedSourceName,
                    ModuleKey = module,
                    RequiredCapability = "executeTools",
                    ApprovalPolicy = "Require User Confirmation in Chat",
                    InputSchemaJson = schema,
                    Description = description ?? string.Empty,
                    IsSystemTool = false,
                    Enabled = true,
                    CreatedAt = now,
                    UpdatedAt = now
                };
                _mcpTools.Add(existing);

                if (!string.IsNullOrWhiteSpace(allowedAgentsCsv))
                {
                    var tokens = allowedAgentsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    var matchingIds = _agents
                        .Where(a => tokens.Any(tok => string.Equals(tok, a.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
                        .Select(a => a.Id)
                        .ToHashSet();
                    if (matchingIds.Count > 0)
                        _toolBindings[existing.Id] = matchingIds;
                }
            }

            var agentNames = _toolBindings.TryGetValue(existing.Id, out var ids)
                ? _agents.Where(a => ids.Contains(a.Id)).OrderBy(a => a.Name).Select(a => a.Name).ToList()
                : new List<string>();

            return Task.FromResult<McpToolDefinition?>(new McpToolDefinition
            {
                Id = existing.Id,
                ServerId = existing.ServerId,
                ToolName = existing.ToolName,
                SourceType = existing.SourceType,
                SourceName = resolvedSourceName,
                ModuleKey = existing.ModuleKey,
                RequiredCapability = existing.RequiredCapability,
                ApprovalPolicy = existing.ApprovalPolicy,
                InputSchemaJson = existing.InputSchemaJson,
                Description = existing.Description,
                IsSystemTool = existing.IsSystemTool,
                Enabled = existing.Enabled,
                AssignedAgentsCsv = string.Join(", ", agentNames),
                CreatedAt = existing.CreatedAt,
                UpdatedAt = existing.UpdatedAt
            });
        }
    }

    public Task<bool> DeleteMcpToolAsync(int id, CancellationToken ct = default)
    {
        lock (_lock)
        {
            var existing = _mcpTools.FirstOrDefault(t => t.Id == id);
            if (existing is null) return Task.FromResult(false);
            if (existing.IsSystemTool)
                throw new InvalidOperationException("Built-in ERP system tools cannot be deleted.");
            _toolBindings.Remove(id);
            return Task.FromResult(_mcpTools.Remove(existing));
        }
    }

    // IConnectorStore
    public Task<IReadOnlyList<ConnectorApiDefinition>> GetConnectorApisAsync(CancellationToken ct = default)
    {
        lock (_lock)
        {
            var list = _connectorApis.Select(a =>
            {
                var key = a.AccessKeyId.HasValue ? _keys.FirstOrDefault(k => k.Id == a.AccessKeyId.Value) : null;
                return new ConnectorApiDefinition
                {
                    Id = a.Id,
                    Name = a.Name,
                    Protocol = a.Protocol,
                    BaseUrl = a.BaseUrl,
                    AuthType = a.AuthType,
                    AccessKeyId = a.AccessKeyId,
                    AccessKeyName = key?.KeyName ?? "None",
                    SecretCiphertext = null,
                    HasSecret = !string.IsNullOrEmpty(a.SecretCiphertext),
                    AccessMode = a.AccessMode,
                    ModuleKey = a.ModuleKey,
                    AllowedAgentsJson = a.AllowedAgentsJson,
                    TimeoutSeconds = a.TimeoutSeconds,
                    HeadersJson = a.HeadersJson,
                    Status = a.Status,
                    HealthStatus = a.HealthStatus,
                    Description = a.Description,
                    CreatedAt = a.CreatedAt,
                    UpdatedAt = a.UpdatedAt
                };
            }).OrderByDescending(a => a.Id).ToList();
            return Task.FromResult<IReadOnlyList<ConnectorApiDefinition>>(list);
        }
    }

    public Task<ConnectorApiDefinition?> UpsertConnectorApiAsync(ConnectorApiDefinition api, CancellationToken ct = default)
    {
        lock (_lock)
        {
            var now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'");
            var key = api.AccessKeyId.HasValue ? _keys.FirstOrDefault(k => k.Id == api.AccessKeyId.Value) : null;
            if (api.Id <= 0)
            {
                var created = new ConnectorApiDefinition
                {
                    Id = Interlocked.Increment(ref _nextConnectorApiId),
                    Name = api.Name,
                    Protocol = api.Protocol,
                    BaseUrl = api.BaseUrl,
                    AuthType = api.AuthType,
                    AccessKeyId = api.AccessKeyId,
                    AccessKeyName = key?.KeyName ?? "None",
                    SecretCiphertext = string.IsNullOrEmpty(api.SecretCiphertext) ? null : api.SecretCiphertext,
                    HasSecret = !string.IsNullOrEmpty(api.SecretCiphertext),
                    AccessMode = api.AccessMode,
                    ModuleKey = api.ModuleKey,
                    AllowedAgentsJson = api.AllowedAgentsJson,
                    TimeoutSeconds = api.TimeoutSeconds,
                    HeadersJson = api.HeadersJson,
                    Status = api.Status,
                    HealthStatus = string.IsNullOrWhiteSpace(api.HealthStatus) ? "Not verified" : api.HealthStatus,
                    Description = api.Description,
                    CreatedAt = now,
                    UpdatedAt = now
                };
                _connectorApis.Add(created);
                return Task.FromResult<ConnectorApiDefinition?>(new ConnectorApiDefinition
                {
                    Id = created.Id,
                    Name = created.Name,
                    Protocol = created.Protocol,
                    BaseUrl = created.BaseUrl,
                    AuthType = created.AuthType,
                    AccessKeyId = created.AccessKeyId,
                    AccessKeyName = created.AccessKeyName,
                    HasSecret = created.HasSecret,
                    AccessMode = created.AccessMode,
                    ModuleKey = created.ModuleKey,
                    AllowedAgentsJson = created.AllowedAgentsJson,
                    TimeoutSeconds = created.TimeoutSeconds,
                    HeadersJson = created.HeadersJson,
                    Status = created.Status,
                    HealthStatus = created.HealthStatus,
                    Description = created.Description,
                    CreatedAt = created.CreatedAt,
                    UpdatedAt = created.UpdatedAt
                });
            }

            var existing = _connectorApis.FirstOrDefault(x => x.Id == api.Id);
            if (existing is null) return Task.FromResult<ConnectorApiDefinition?>(null);

            existing.Name = api.Name;
            existing.Protocol = api.Protocol;
            existing.BaseUrl = api.BaseUrl;
            existing.AuthType = api.AuthType;
            existing.AccessKeyId = api.AccessKeyId;
            existing.AccessKeyName = key?.KeyName ?? "None";
            if (!string.IsNullOrEmpty(api.SecretCiphertext))
                existing.SecretCiphertext = api.SecretCiphertext;
            existing.HasSecret = !string.IsNullOrEmpty(existing.SecretCiphertext);
            existing.AccessMode = api.AccessMode;
            existing.ModuleKey = api.ModuleKey;
            existing.AllowedAgentsJson = api.AllowedAgentsJson;
            existing.TimeoutSeconds = api.TimeoutSeconds;
            existing.HeadersJson = api.HeadersJson;
            existing.Status = api.Status;
            existing.Description = api.Description;
            existing.UpdatedAt = now;

            return Task.FromResult<ConnectorApiDefinition?>(new ConnectorApiDefinition
            {
                Id = existing.Id,
                Name = existing.Name,
                Protocol = existing.Protocol,
                BaseUrl = existing.BaseUrl,
                AuthType = existing.AuthType,
                AccessKeyId = existing.AccessKeyId,
                AccessKeyName = existing.AccessKeyName,
                HasSecret = existing.HasSecret,
                AccessMode = existing.AccessMode,
                ModuleKey = existing.ModuleKey,
                AllowedAgentsJson = existing.AllowedAgentsJson,
                TimeoutSeconds = existing.TimeoutSeconds,
                HeadersJson = existing.HeadersJson,
                Status = existing.Status,
                HealthStatus = existing.HealthStatus,
                Description = existing.Description,
                CreatedAt = existing.CreatedAt,
                UpdatedAt = existing.UpdatedAt
            });
        }
    }

    public Task<bool> UpdateConnectorApiHealthAsync(int id, string status, string healthStatus, CancellationToken ct = default)
    {
        lock (_lock)
        {
            var existing = _connectorApis.FirstOrDefault(x => x.Id == id);
            if (existing is null) return Task.FromResult(false);
            existing.Status = status;
            existing.HealthStatus = healthStatus;
            existing.UpdatedAt = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'");
            return Task.FromResult(true);
        }
    }

    public Task<string?> GetConnectorApiSecretAsync(int id, CancellationToken ct = default)
    {
        lock (_lock)
        {
            return Task.FromResult(_connectorApis.FirstOrDefault(x => x.Id == id)?.SecretCiphertext);
        }
    }

    public Task<bool> DeleteConnectorApiAsync(int id, CancellationToken ct = default)
    {
        lock (_lock) { return Task.FromResult(_connectorApis.RemoveAll(x => x.Id == id) > 0); }
    }

    public Task<IReadOnlyList<ConnectorDataSourceDefinition>> GetConnectorDataSourcesAsync(CancellationToken ct = default)
    {
        lock (_lock)
        {
            var list = _connectorDataSources.Select(d => new ConnectorDataSourceDefinition
            {
                Id = d.Id,
                Name = d.Name,
                Mode = d.Mode,
                ModuleKey = d.ModuleKey,
                Status = d.Status,
                SourceEngine = d.SourceEngine,
                SourceHost = d.SourceHost,
                SourcePort = d.SourcePort,
                SourceDatabase = d.SourceDatabase,
                SourceUsername = d.SourceUsername,
                SourcePasswordCiphertext = null,
                HasSourcePassword = !string.IsNullOrEmpty(d.SourcePasswordCiphertext),
                SslMode = d.SslMode,
                AllowedAgentsJson = d.AllowedAgentsJson,
                TargetDestination = d.TargetDestination,
                TargetEngine = d.TargetEngine,
                TargetHost = d.TargetHost,
                TargetPort = d.TargetPort,
                TargetDatabase = d.TargetDatabase,
                TargetUsername = d.TargetUsername,
                TargetPasswordCiphertext = null,
                HasTargetPassword = !string.IsNullOrEmpty(d.TargetPasswordCiphertext),
                SyncMode = d.SyncMode,
                Schedule = d.Schedule,
                LastSyncStatus = d.LastSyncStatus,
                RowsSynced = d.RowsSynced,
                CreatedAt = d.CreatedAt,
                UpdatedAt = d.UpdatedAt,
                Mappings = _connectorMappings.Where(m => m.DataSourceId == d.Id).ToList(),
                RecentLogs = _connectorSyncLogs.Where(l => l.DataSourceId == d.Id).OrderByDescending(l => l.Id).Take(10).ToList()
            }).OrderByDescending(d => d.Id).ToList();
            return Task.FromResult<IReadOnlyList<ConnectorDataSourceDefinition>>(list);
        }
    }

    public Task<ConnectorDataSourceDefinition?> UpsertConnectorDataSourceAsync(ConnectorDataSourceDefinition ds, CancellationToken ct = default)
    {
        lock (_lock)
        {
            var now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'");
            ConnectorDataSourceDefinition target;
            if (ds.Id <= 0)
            {
                target = new ConnectorDataSourceDefinition
                {
                    Id = Interlocked.Increment(ref _nextConnectorDsId),
                    CreatedAt = now,
                    LastSyncStatus = "Never synced",
                    RowsSynced = 0
                };
                _connectorDataSources.Add(target);
            }
            else
            {
                var found = _connectorDataSources.FirstOrDefault(x => x.Id == ds.Id);
                if (found is null) return Task.FromResult<ConnectorDataSourceDefinition?>(null);
                target = found;
            }

            target.Name = ds.Name;
            target.Mode = ds.Mode;
            target.ModuleKey = ds.ModuleKey;
            target.Status = ds.Status;
            target.SourceEngine = ds.SourceEngine;
            target.SourceHost = ds.SourceHost;
            target.SourcePort = ds.SourcePort;
            target.SourceDatabase = ds.SourceDatabase;
            target.SourceUsername = ds.SourceUsername;
            if (!string.IsNullOrEmpty(ds.SourcePasswordCiphertext))
                target.SourcePasswordCiphertext = ds.SourcePasswordCiphertext;
            target.HasSourcePassword = !string.IsNullOrEmpty(target.SourcePasswordCiphertext);
            target.SslMode = ds.SslMode;
            target.AllowedAgentsJson = ds.AllowedAgentsJson;
            target.TargetDestination = ds.TargetDestination;
            target.TargetEngine = ds.TargetEngine;
            target.TargetHost = ds.TargetHost;
            target.TargetPort = ds.TargetPort;
            target.TargetDatabase = ds.TargetDatabase;
            target.TargetUsername = ds.TargetUsername;
            if (!string.IsNullOrEmpty(ds.TargetPasswordCiphertext))
                target.TargetPasswordCiphertext = ds.TargetPasswordCiphertext;
            target.HasTargetPassword = !string.IsNullOrEmpty(target.TargetPasswordCiphertext);
            target.SyncMode = ds.SyncMode;
            target.Schedule = ds.Schedule;
            target.UpdatedAt = now;

            return Task.FromResult<ConnectorDataSourceDefinition?>(new ConnectorDataSourceDefinition
            {
                Id = target.Id,
                Name = target.Name,
                Mode = target.Mode,
                ModuleKey = target.ModuleKey,
                Status = target.Status,
                SourceEngine = target.SourceEngine,
                SourceHost = target.SourceHost,
                SourcePort = target.SourcePort,
                SourceDatabase = target.SourceDatabase,
                SourceUsername = target.SourceUsername,
                HasSourcePassword = target.HasSourcePassword,
                SslMode = target.SslMode,
                AllowedAgentsJson = target.AllowedAgentsJson,
                TargetDestination = target.TargetDestination,
                TargetEngine = target.TargetEngine,
                TargetHost = target.TargetHost,
                TargetPort = target.TargetPort,
                TargetDatabase = target.TargetDatabase,
                TargetUsername = target.TargetUsername,
                HasTargetPassword = target.HasTargetPassword,
                SyncMode = target.SyncMode,
                Schedule = target.Schedule,
                LastSyncStatus = target.LastSyncStatus,
                RowsSynced = target.RowsSynced,
                CreatedAt = target.CreatedAt,
                UpdatedAt = target.UpdatedAt
            });
        }
    }

    public Task<IReadOnlyList<ConnectorTableMapping>> GetConnectorTableMappingsAsync(int dataSourceId, CancellationToken ct = default)
    {
        lock (_lock)
        {
            return Task.FromResult<IReadOnlyList<ConnectorTableMapping>>(
                _connectorMappings.Where(m => m.DataSourceId == dataSourceId).OrderBy(m => m.Id).ToList());
        }
    }

    public Task SetConnectorTableMappingsAsync(int dataSourceId, IEnumerable<ConnectorTableMapping> mappings, CancellationToken ct = default)
    {
        lock (_lock)
        {
            _connectorMappings.RemoveAll(m => m.DataSourceId == dataSourceId);
            foreach (var m in mappings)
            {
                _connectorMappings.Add(new ConnectorTableMapping
                {
                    Id = Interlocked.Increment(ref _nextConnectorMappingId),
                    DataSourceId = dataSourceId,
                    SourceTable = m.SourceTable,
                    WatermarkColumn = m.WatermarkColumn,
                    TargetTable = m.TargetTable,
                    Enabled = m.Enabled
                });
            }
        }
        return Task.CompletedTask;
    }

    public Task<bool> UpdateConnectorDataSourceSyncStatusAsync(
        int id,
        string status,
        string lastSyncStatus,
        long rowsSynced,
        string startedAt,
        string completedAt,
        string logStatus,
        string logMessage,
        CancellationToken ct = default)
    {
        lock (_lock)
        {
            var ds = _connectorDataSources.FirstOrDefault(x => x.Id == id);
            if (ds is null) return Task.FromResult(false);
            ds.Status = status;
            ds.LastSyncStatus = lastSyncStatus;
            ds.RowsSynced += rowsSynced;
            ds.UpdatedAt = completedAt;
            _connectorSyncLogs.Add(new ConnectorSyncLog
            {
                Id = Interlocked.Increment(ref _nextConnectorLogId),
                DataSourceId = id,
                StartedAt = startedAt,
                CompletedAt = completedAt,
                RowsSynced = rowsSynced,
                Status = logStatus,
                Message = logMessage
            });
            return Task.FromResult(true);
        }
    }

    public Task<IReadOnlyList<ConnectorSyncLog>> GetConnectorSyncLogsAsync(int dataSourceId, CancellationToken ct = default)
    {
        lock (_lock)
        {
            return Task.FromResult<IReadOnlyList<ConnectorSyncLog>>(
                _connectorSyncLogs.Where(l => l.DataSourceId == dataSourceId).OrderByDescending(l => l.Id).Take(20).ToList());
        }
    }

    public Task<(string? SourcePasswordCiphertext, string? TargetPasswordCiphertext)?> GetConnectorDataSourceSecretsAsync(int id, CancellationToken ct = default)
    {
        lock (_lock)
        {
            var ds = _connectorDataSources.FirstOrDefault(x => x.Id == id);
            if (ds is null) return Task.FromResult<(string?, string?)?>(null);
            return Task.FromResult<(string?, string?)?>((ds.SourcePasswordCiphertext, ds.TargetPasswordCiphertext));
        }
    }

    public Task<bool> DeleteConnectorDataSourceAsync(int id, CancellationToken ct = default)
    {
        lock (_lock)
        {
            _connectorMappings.RemoveAll(m => m.DataSourceId == id);
            _connectorSyncLogs.RemoveAll(l => l.DataSourceId == id);
            return Task.FromResult(_connectorDataSources.RemoveAll(d => d.Id == id) > 0);
        }
    }
}
