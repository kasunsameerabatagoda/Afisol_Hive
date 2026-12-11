namespace HiveP.Application.DTOs;

public sealed record ToolsMcpSettings(bool AllowPrivateEndpoints = false);

public sealed record McpServerTestSyncResult(
    int ServerId,
    string Status,
    string HealthStatus,
    string LastSyncedAt,
    string Message,
    int DiscoveredToolsCount);

public sealed record AccessKeySecretRecord(
    int Id,
    int AgentId,
    string AgentName,
    [property: System.Text.Json.Serialization.JsonIgnore] string? SecretKey,
    string ExpiresAt,
    string Status);

public sealed record McpBearerAuthContext(
    int AccessKeyId,
    int AgentId,
    string AgentName);

public sealed record McpToolExecutionResult(
    bool IsAllowed,
    bool RequiresConfirmation,
    bool IsSuccess,
    string Content,
    string? ErrorMessage = null,
    string? BlockReason = null);
