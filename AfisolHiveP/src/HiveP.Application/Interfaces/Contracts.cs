using HiveP.Application.DTOs;
using HiveP.Domain.Entities;
using HiveP.Domain.Enums;

namespace HiveP.Application.Interfaces;

public interface IChatHub
{
    Task SendMessageAsync(SendMessageRequest request);
    Task SendAttachmentAsync(SendAttachmentRequest request);
    Task JoinChatAsync(string chatId);
    Task LeaveChatAsync(string chatId);
    Task SetTypingAsync(string chatId, bool isTyping);
    Task MarkReadAsync(string chatId, string messageId);
}

public interface IRealtimeNotifier
{
    Task NotifyMessageAsync(int chatId, int recipientUserId, MessageDto message, CancellationToken ct = default);
    Task NotifyTaskUpdatedAsync(ProjectTask task, CancellationToken ct = default);
}

public interface IAgentService
{
    AgentKind Kind { get; }
    Task<AgentReply> ReplyAsync(AgentContext context, CancellationToken ct = default);
    Task<DocumentUnderstanding> UnderstandAsync(Stream content, string fileName, string contentType, string? instruction = null, CancellationToken ct = default);
    Task<string> BuildConversationContextAsync(int chatId, int messageLimit = 20, CancellationToken ct = default);
}

public interface IChatStore
{
    Task<User?> GetUserAsync(int userId, CancellationToken ct = default);
    Task<User?> GetUserByEmailAsync(string email, CancellationToken ct = default);
    Task<IReadOnlyList<User>> SearchUsersAsync(string query, CancellationToken ct = default);
    Task<User> GetDefaultAgentUserAsync(CancellationToken ct = default);
    Task<User?> GetAgentUserByKindAsync(AgentKind kind, CancellationToken ct = default);
    Task<IReadOnlyList<User>> GetChatMembersAsync(int chatId, CancellationToken ct = default);
    Task<IReadOnlyList<Chat>> GetUserChatsAsync(int userId, CancellationToken ct = default);
    Task<Chat?> GetChatAsync(int chatId, CancellationToken ct = default);
    Task<Chat> CreateChatAsync(ChatType type, string name, int creatorId, IEnumerable<int> memberIds, CancellationToken ct = default);
    Task AddMemberAsync(int chatId, int userId, CancellationToken ct = default);
    Task<bool> IsMemberAsync(int chatId, int userId, CancellationToken ct = default);
    Task ClearChatMessagesAsync(int chatId, CancellationToken ct = default);
    Task DeleteChatAsync(int chatId, CancellationToken ct = default);
    Task<Message> AddMessageAsync(int chatId, int senderId, string content, int? replyToId = null, MessageType type = MessageType.Text, string? forwardedFrom = null, CancellationToken ct = default);
    Task<bool?> ToggleStarMessageAsync(int chatId, int messageId, CancellationToken ct = default);
    Task<IReadOnlyList<ReactionSummaryDto>?> ToggleReactionAsync(int chatId, int messageId, int userId, string emoji, CancellationToken ct = default);
    Task<bool> DeleteMessageAsync(int chatId, int messageId, CancellationToken ct = default);
    Task<Attachment> AddAttachmentAsync(int messageId, string fileName, string contentType, long sizeBytes, string storageUrl, CancellationToken ct = default);
    Task<Attachment?> GetAttachmentAsync(int attachmentId, CancellationToken ct = default);
    Task<int?> GetChatIdForAttachmentAsync(int attachmentId, CancellationToken ct = default);
    Task<DocumentAnalysis> AddAnalysisAsync(int messageId, DocumentUnderstanding understanding, CancellationToken ct = default);
    Task<DocumentAnalysis?> GetAnalysisForMessageAsync(int messageId, CancellationToken ct = default);
    Task<MessageDto?> GetMessageDtoAsync(int messageId, CancellationToken ct = default);
    Task<IReadOnlyList<MessageDto>> GetMessagesAsync(int chatId, long? beforeSequence = null, int limit = 50, CancellationToken ct = default);
    Task<IReadOnlyList<MessageDto>> GetMessagesAfterSequenceAsync(int chatId, long lastKnownSequence, CancellationToken ct = default);
}

public interface ITaskStore
{
    Task<IReadOnlyList<ProjectTask>> GetTasksAsync(CancellationToken ct = default);
    Task<ProjectTask> CreateTaskAsync(string title, TaskPriority priority, int? assigneeId, int startDay, int durationDays, int estimatedHours, int? sourceMessageId = null, CancellationToken ct = default);
    Task<ProjectTask?> UpdateTaskAsync(int taskId, TaskWorkflowStatus? status, int? assigneeId, int? startDay, int? durationDays, CancellationToken ct = default);
    Task<bool> DeleteTaskAsync(int taskId, CancellationToken ct = default);
    Task<(IReadOnlyList<string> Changes, string Summary)> OptimizeWorkloadAsync(CancellationToken ct = default);
}

public interface IJwtTokenService
{
    string IssueToken(User user);
    int? ValidateToken(string token);
    void RevokeToken(string token);
}

public interface IAgentStore
{
    Task<IReadOnlyList<AgentDefinition>> GetAgentsAsync(CancellationToken ct = default);
    Task<AgentDefinition> UpsertAgentAsync(AgentDefinition agent, CancellationToken ct = default);
    Task DeleteAgentAsync(int id, CancellationToken ct = default);
}

public interface IAccessKeyStore
{
    Task<IReadOnlyList<AgentAccessKey>> GetAccessKeysAsync(CancellationToken ct = default);
    Task<AgentAccessKey> CreateAccessKeyAsync(int agentId, string keyName, string expiresAt, string? secretKey = null, CancellationToken ct = default);
    Task<AgentAccessKey?> UpdateAccessKeyAsync(int id, int agentId, string keyName, string expiresAt, string status, string? secretKey = null, CancellationToken ct = default);
    Task<string?> GetActiveSecretForAgentAsync(string agentName, CancellationToken ct = default);
    Task<AccessKeySecretRecord?> GetAccessKeySecretRecordAsync(int keyId, CancellationToken ct = default);
    Task<IReadOnlyList<AccessKeySecretRecord>> GetActiveAccessKeySecretsAsync(CancellationToken ct = default);
    Task<bool> RevokeAccessKeyAsync(int id, CancellationToken ct = default);
    Task<bool> DeleteAccessKeyAsync(int id, CancellationToken ct = default);
}

public interface IScopeEnforcer
{
    Task<bool> IsAdminAsync(int userId, CancellationToken ct = default);
    Task<ScopeEvaluationResult> EnforceUserActionAsync(int userId, string module, string capability, string attemptedAction, string? explicitDepartment = null, CancellationToken ct = default);
    Task<ScopeEvaluationResult> EnforceUserAttachmentAsync(int userId, string fileName, string? contextText = null, bool isUpload = false, CancellationToken ct = default);
    Task<ScopeEvaluationResult> EnforceAgentPromptAsync(int initiatorUserId, string agentName, string prompt, CancellationToken ct = default);
    Task<ScopeEvaluationResult> EnforceAgentToolAsync(int initiatorUserId, string callingAgentName, string toolName, string actionSummary, string? targetAgentName = null, CancellationToken ct = default);
    Task<string> GetAgentScopeSummaryAsync(string agentName, CancellationToken ct = default);
}

public interface IMcpToolStore
{
    Task<IReadOnlyList<McpServerDefinition>> GetMcpServersAsync(CancellationToken ct = default);
    Task<McpServerDefinition?> UpsertMcpServerAsync(McpServerDefinition server, CancellationToken ct = default);
    Task<bool> UpdateMcpServerHealthAsync(int id, string status, string healthStatus, string lastSyncedAt, CancellationToken ct = default);
    Task<bool> DeleteMcpServerAsync(int id, CancellationToken ct = default);
    Task<IReadOnlyList<McpToolDefinition>> GetMcpToolsAsync(CancellationToken ct = default);
    Task<McpToolDefinition?> UpsertMcpToolAsync(McpToolDefinition tool, CancellationToken ct = default);
    Task<McpToolDefinition?> UpsertSyncedMcpToolAsync(int serverId, string sourceName, string toolName, string description, string inputSchemaJson, string defaultModule, string allowedAgentsCsv, CancellationToken ct = default);
    Task SetToolAgentBindingsAsync(int toolId, IEnumerable<int> agentIds, CancellationToken ct = default);
    Task<bool> DeleteMcpToolAsync(int id, CancellationToken ct = default);
}

public interface IMcpRuntimeService
{
    Task<McpServerTestSyncResult?> TestAndSyncServerAsync(int serverId, CancellationToken ct = default);
    Task<McpToolExecutionResult> InvokeMcpToolAsync(int toolId, System.Text.Json.JsonElement arguments, int initiatorUserId, string callingAgentName, bool userConfirmed, CancellationToken ct = default);
    Task<McpToolExecutionResult> InvokeMcpToolByNameAsync(string toolName, System.Text.Json.JsonElement arguments, int initiatorUserId, string callingAgentName, bool userConfirmed, CancellationToken ct = default);
    Task<McpBearerAuthContext?> AuthenticateMcpBearerAsync(string rawToken, CancellationToken ct = default);
    Task<McpToolExecutionResult> ExecuteInboundHiveToolAsync(McpBearerAuthContext authContext, string toolName, System.Text.Json.JsonElement arguments, CancellationToken ct = default);
}

public interface IConnectorSecretProtector
{
    string Protect(string plaintext);
    string Unprotect(string ciphertext);
}

public interface IAccessKeySecretProtector
{
    string Protect(string plaintext);
    string Unprotect(string ciphertext);
}

public interface IConnectorStore
{
    Task<IReadOnlyList<ConnectorApiDefinition>> GetConnectorApisAsync(CancellationToken ct = default);
    Task<ConnectorApiDefinition?> UpsertConnectorApiAsync(ConnectorApiDefinition api, CancellationToken ct = default);
    Task<bool> UpdateConnectorApiHealthAsync(int id, string status, string healthStatus, CancellationToken ct = default);
    Task<string?> GetConnectorApiSecretAsync(int id, CancellationToken ct = default);
    Task<bool> DeleteConnectorApiAsync(int id, CancellationToken ct = default);

    Task<IReadOnlyList<ConnectorDataSourceDefinition>> GetConnectorDataSourcesAsync(CancellationToken ct = default);
    Task<ConnectorDataSourceDefinition?> UpsertConnectorDataSourceAsync(ConnectorDataSourceDefinition ds, CancellationToken ct = default);
    Task<IReadOnlyList<ConnectorTableMapping>> GetConnectorTableMappingsAsync(int dataSourceId, CancellationToken ct = default);
    Task SetConnectorTableMappingsAsync(int dataSourceId, IEnumerable<ConnectorTableMapping> mappings, CancellationToken ct = default);
    Task<bool> UpdateConnectorDataSourceSyncStatusAsync(int id, string status, string lastSyncStatus, long rowsSynced, string startedAt, string completedAt, string logStatus, string logMessage, CancellationToken ct = default);
    Task<IReadOnlyList<ConnectorSyncLog>> GetConnectorSyncLogsAsync(int dataSourceId, CancellationToken ct = default);
    Task<(string? SourcePasswordCiphertext, string? TargetPasswordCiphertext)?> GetConnectorDataSourceSecretsAsync(int id, CancellationToken ct = default);
    Task<bool> DeleteConnectorDataSourceAsync(int id, CancellationToken ct = default);
}
