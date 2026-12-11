using HiveP.Domain.Enums;

namespace HiveP.Domain.Entities;

public sealed class User
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? AvatarUrl { get; set; }
    public PresenceStatus Status { get; set; } = PresenceStatus.Offline;
    public DateTimeOffset LastSeenAt { get; set; } = DateTimeOffset.UtcNow;
    public UserRole Role { get; set; } = UserRole.Developer;
    public bool IsAgent { get; set; }
    public AgentKind? AgentKind { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? PasswordHash { get; set; }
}

public sealed class Chat
{
    public int Id { get; set; }
    public ChatType Type { get; set; } = ChatType.Direct;
    public string Name { get; set; } = string.Empty;
    public string? AvatarUrl { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public int? LastMessageId { get; set; }
    public ICollection<ChatMember> Members { get; set; } = new List<ChatMember>();
    public ICollection<Message> Messages { get; set; } = new List<Message>();
}

public sealed class ChatMember
{
    public int ChatId { get; set; }
    public int UserId { get; set; }
    public ChatMemberRole Role { get; set; } = ChatMemberRole.Member;
    public DateTimeOffset JoinedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastReadAt { get; set; }
    public bool IsMuted { get; set; }
}

public sealed class Message
{
    public int Id { get; set; }
    public int ChatId { get; set; }
    public int SenderId { get; set; }
    public MessageType Type { get; set; } = MessageType.Text;
    public string Content { get; set; } = string.Empty;
    public int? ReplyToMessageId { get; set; }
    public string? ForwardedFrom { get; set; }
    public long Sequence { get; set; }
    public MessageDeliveryStatus Status { get; set; } = MessageDeliveryStatus.Sent;
    public bool IsStarred { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? EditedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public ICollection<Attachment> Attachments { get; set; } = new List<Attachment>();
    public ICollection<MessageReaction> Reactions { get; set; } = new List<MessageReaction>();
    public DocumentAnalysis? Analysis { get; set; }
}

public sealed class MessageReaction
{
    public int Id { get; set; }
    public int MessageId { get; set; }
    public int UserId { get; set; }
    public string Emoji { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Attachment
{
    public int Id { get; set; }
    public int MessageId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string StorageUrl { get; set; } = string.Empty;
    public string? ThumbnailUrl { get; set; }
    public string Checksum { get; set; } = string.Empty;
    public ScanStatus ScanStatus { get; set; } = ScanStatus.Pending;
}

public sealed class DocumentAnalysis
{
    public int Id { get; set; }
    public int MessageId { get; set; }
    public string Summary { get; set; } = string.Empty;
    public string DetailedAnalysis { get; set; } = string.Empty;
    public List<string> KeyPoints { get; set; } = new();
    public string Sentiment { get; set; } = "Neutral";
    public List<string> SuggestedActions { get; set; } = new();
    public string ModelUsed { get; set; } = "claude-sonnet";
    public int TokensUsed { get; set; }
    public DateTimeOffset AnalysedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class ProjectTask
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public TaskWorkflowStatus Status { get; set; } = TaskWorkflowStatus.Open;
    public TaskPriority Priority { get; set; } = TaskPriority.Normal;
    public int? AssigneeId { get; set; }
    public int? SourceMessageId { get; set; }
    public int StartDay { get; set; } = 1;
    public int DurationDays { get; set; } = 3;
    public int EstimatedHours { get; set; } = 8;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class AgentDefinition
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string AgentType { get; set; } = "System Agent";
    public string OwnerName { get; set; } = "Kasun";
    public string Description { get; set; } = string.Empty;
    public string Provider { get; set; } = "AFISOL AI";
    public string EndpointUrl { get; set; } = string.Empty;
    public bool IsEnabled { get; set; } = true;
}

public sealed class AgentAccessKey
{
    public int Id { get; set; }
    public int AgentId { get; set; }
    public string AgentName { get; set; } = string.Empty;
    public string AgentDescription { get; set; } = string.Empty;
    public string KeyName { get; set; } = string.Empty;
    public string TokenPreview { get; set; } = string.Empty;
    [System.Text.Json.Serialization.JsonIgnore]
    public string? SecretKey { get; set; }
    public string CreatedAt { get; set; } = string.Empty;
    public string ExpiresAt { get; set; } = string.Empty;
    public string Status { get; set; } = "Active";
}

public sealed class Department
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class PermissionScope
{
    public int Id { get; set; }
    public string TargetType { get; set; } = "Agent";
    public int TargetId { get; set; }
    public string PresetName { get; set; } = "Custom";
    public string AllowedDepartments { get; set; } = "[]";
    public bool StrictScopeEnforcement { get; set; } = true;
    public string BlockedResponseTemplate { get; set; } = "Action blocked by Permission & Scope policy.";
    public string ModuleCapabilitiesJson { get; set; } = "{}";
    public bool IsActive { get; set; } = true;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class ScopeAuditLog
{
    public int Id { get; set; }
    public string TargetType { get; set; } = "Agent";
    public int TargetId { get; set; }
    public int? ActorUserId { get; set; }
    public string AttemptedAction { get; set; } = string.Empty;
    public string? RequiredDepartment { get; set; }
    public string Outcome { get; set; } = "Blocked";
    public string Reason { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class McpServerDefinition
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Transport { get; set; } = "Streamable HTTP";
    public string EndpointOrCommand { get; set; } = string.Empty;
    public int? AccessKeyId { get; set; }
    public string AccessKeyName { get; set; } = "None";
    public string DefaultModule { get; set; } = "tasks";
    public int TimeoutSeconds { get; set; } = 30;
    public string Status { get; set; } = "Disconnected";
    public string HealthStatus { get; set; } = "Not verified";
    public string LastSyncedAt { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string AllowedAgentsCsv { get; set; } = string.Empty;
    public int ToolCount { get; set; }
    public string CreatedAt { get; set; } = string.Empty;
    public string UpdatedAt { get; set; } = string.Empty;
}

public sealed class McpToolDefinition
{
    public int Id { get; set; }
    public int? ServerId { get; set; }
    public string ToolName { get; set; } = string.Empty;
    public string SourceType { get; set; } = "Custom Webhook Tool";
    public string SourceName { get; set; } = "Custom Webhook Tool";
    public string ModuleKey { get; set; } = "tasks";
    public string RequiredCapability { get; set; } = "executeTools";
    public string ApprovalPolicy { get; set; } = "Require User Confirmation in Chat";
    public string InputSchemaJson { get; set; } = "{}";
    public string Description { get; set; } = string.Empty;
    public bool IsSystemTool { get; set; }
    public bool Enabled { get; set; } = true;
    public string AssignedAgentsCsv { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
    public string UpdatedAt { get; set; } = string.Empty;
}

public sealed class ConnectorApiDefinition
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Protocol { get; set; } = "REST JSON";
    public string BaseUrl { get; set; } = string.Empty;
    public string AuthType { get; set; } = "None";
    public int? AccessKeyId { get; set; }
    public string AccessKeyName { get; set; } = "None";
    [System.Text.Json.Serialization.JsonIgnore]
    public string? SecretCiphertext { get; set; }
    public bool HasSecret { get; set; }
    public string AccessMode { get; set; } = "Read-Only GET";
    public string ModuleKey { get; set; } = "tasks";
    public string AllowedAgentsJson { get; set; } = "[]";
    public int TimeoutSeconds { get; set; } = 30;
    public string HeadersJson { get; set; } = "{}";
    public string Status { get; set; } = "Healthy";
    public string HealthStatus { get; set; } = "Not verified";
    public string Description { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
    public string UpdatedAt { get; set; } = string.Empty;
}

public sealed class ConnectorDataSourceDefinition
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Mode { get; set; } = "DB-to-DB Sync";
    public string ModuleKey { get; set; } = "finance";
    public string Status { get; set; } = "Healthy";
    public string SourceEngine { get; set; } = "PostgreSQL";
    public string SourceHost { get; set; } = string.Empty;
    public int SourcePort { get; set; } = 5432;
    public string SourceDatabase { get; set; } = string.Empty;
    public string SourceUsername { get; set; } = string.Empty;
    [System.Text.Json.Serialization.JsonIgnore]
    public string? SourcePasswordCiphertext { get; set; }
    public bool HasSourcePassword { get; set; }
    public string SslMode { get; set; } = "Require";
    public string AllowedAgentsJson { get; set; } = "[]";
    public string TargetDestination { get; set; } = "AFISOL Hive DB";
    public string TargetEngine { get; set; } = "PostgreSQL";
    public string TargetHost { get; set; } = string.Empty;
    public int TargetPort { get; set; } = 1433;
    public string TargetDatabase { get; set; } = string.Empty;
    public string TargetUsername { get; set; } = string.Empty;
    [System.Text.Json.Serialization.JsonIgnore]
    public string? TargetPasswordCiphertext { get; set; }
    public bool HasTargetPassword { get; set; }
    public string SyncMode { get; set; } = "Incremental Watermark";
    public string Schedule { get; set; } = "Manual";
    public string LastSyncStatus { get; set; } = "Never synced";
    public long RowsSynced { get; set; }
    public string CreatedAt { get; set; } = string.Empty;
    public string UpdatedAt { get; set; } = string.Empty;
    public List<ConnectorTableMapping> Mappings { get; set; } = new();
    public List<ConnectorSyncLog> RecentLogs { get; set; } = new();
}

public sealed class ConnectorTableMapping
{
    public int Id { get; set; }
    public int DataSourceId { get; set; }
    public string SourceTable { get; set; } = string.Empty;
    public string WatermarkColumn { get; set; } = "id";
    public string TargetTable { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
}

public sealed class ConnectorSyncLog
{
    public int Id { get; set; }
    public int DataSourceId { get; set; }
    public string StartedAt { get; set; } = string.Empty;
    public string CompletedAt { get; set; } = string.Empty;
    public long RowsSynced { get; set; }
    public string Status { get; set; } = "Success";
    public string Message { get; set; } = string.Empty;
}
