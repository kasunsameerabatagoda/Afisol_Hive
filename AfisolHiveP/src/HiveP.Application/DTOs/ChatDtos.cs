using HiveP.Domain.Enums;

namespace HiveP.Application.DTOs;

public sealed record SendMessageRequest(int ChatId, string Content, int? ReplyToMessageId = null);
public sealed record SendAttachmentRequest(int ChatId, string FileName, string ContentType, long SizeBytes);

public sealed record AttachmentDto(int Id, string FileName, string ContentType, long SizeBytes, string Url);

public sealed record ReactionSummaryDto(string Emoji, int Count, IReadOnlyList<int> UserIds, IReadOnlyList<string> UserNames);

public sealed record MessageDto(
    int Id,
    int ChatId,
    int SenderId,
    string SenderName,
    bool SenderIsAgent,
    MessageType Type,
    string Content,
    long Sequence,
    MessageDeliveryStatus Status,
    DateTimeOffset CreatedAt,
    int? ReplyToMessageId = null,
    string? ReplyToText = null,
    string? ForwardedFrom = null,
    bool IsStarred = false,
    IReadOnlyList<AttachmentDto>? Attachments = null,
    IReadOnlyList<ReactionSummaryDto>? Reactions = null);

public sealed record AgentContext(
    int ChatId,
    int TriggerMessageId,
    string Prompt,
    IReadOnlyList<MessageDto> RecentMessages,
    int? ReplyToMessageId = null,
    int SenderId = 0,
    string SenderName = "",
    int AgentUserId = 0,
    string AgentName = "Agent",
    AgentKind AgentKind = AgentKind.Bob,
    int? InitiatorUserId = null);

public sealed record AgentReply(string Content, string Summary, IReadOnlyList<string> KeyPoints, IReadOnlyList<string> SuggestedActions, string ModelUsed, int TokensUsed);
public sealed record DocumentUnderstanding(string Summary, string DetailedAnalysis, IReadOnlyList<string> KeyPoints, IReadOnlyList<string> SuggestedActions);
