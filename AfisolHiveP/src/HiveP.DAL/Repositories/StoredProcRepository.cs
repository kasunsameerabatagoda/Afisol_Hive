using System.Data;
using System.Text.Json;
using HiveP.Application.DTOs;
using HiveP.Domain.Entities;
using HiveP.Domain.Enums;
using Npgsql;

namespace HiveP.DAL.Repositories;

/// <summary>
/// Data Access Layer (DAL) — executes PostgreSQL Stored Procedures & Functions via Npgsql.
/// </summary>
public sealed class StoredProcRepository
{
    private readonly string _connectionString;

    public StoredProcRepository(string connectionString) => _connectionString = connectionString;

    private async Task<NpgsqlConnection> OpenAsync(CancellationToken ct)
    {
        var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        return conn;
    }

    public async Task<User?> GetUserByEmailAsync(string email, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("SELECT id, username, full_name, email, role::text, is_agent FROM fn_get_user_by_email(@p_email)", conn);
        cmd.Parameters.AddWithValue("p_email", email);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return new User
        {
            Id = r.GetInt32(0),
            Username = r.IsDBNull(1) ? "" : r.GetString(1),
            DisplayName = r.GetString(2),
            Email = r.GetString(3),
            Role = Enum.TryParse<UserRole>(r.GetString(4), true, out var role) ? role : UserRole.Developer,
            IsAgent = r.GetBoolean(5)
        };
    }

    public async Task<IReadOnlyList<Chat>> GetUserChatsAsync(int userId, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("SELECT id, type::text, name, updated_at FROM fn_get_user_chats(@p_user_id)", conn);
        cmd.Parameters.AddWithValue("p_user_id", userId);
        var list = new List<Chat>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new Chat
            {
                Id = r.GetInt32(0),
                Type = Enum.Parse<ChatType>(r.GetString(1), true),
                Name = r.GetString(2),
                UpdatedAt = r.GetFieldValue<DateTimeOffset>(3)
            });
        }
        return list;
    }

    public async Task CreateChatAsync(int chatId, ChatType type, string name, int creatorId, int[] memberIds, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("CALL sp_create_chat(@p_chat_id, @p_type::chat_type, @p_name, @p_creator_id, @p_member_ids)", conn);
        cmd.Parameters.AddWithValue("p_chat_id", chatId);
        cmd.Parameters.AddWithValue("p_type", type.ToString());
        cmd.Parameters.AddWithValue("p_name", name);
        cmd.Parameters.AddWithValue("p_creator_id", creatorId);
        cmd.Parameters.AddWithValue("p_member_ids", memberIds);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<long> AddChatMessageAsync(int msgId, int chatId, int senderId, MessageType type, string content, int? replyToId = null, string? forwardedFrom = null, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("CALL sp_add_chat_message(@p_id, @p_chat_id, @p_sender_id, @p_type::chat_message_type, @p_content, @p_reply_to_id, @p_forwarded_from, @p_sequence)", conn);
        cmd.Parameters.AddWithValue("p_id", msgId);
        cmd.Parameters.AddWithValue("p_chat_id", chatId);
        cmd.Parameters.AddWithValue("p_sender_id", senderId);
        cmd.Parameters.AddWithValue("p_type", type.ToString());
        cmd.Parameters.AddWithValue("p_content", content);
        cmd.Parameters.AddWithValue("p_reply_to_id", (object?)replyToId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("p_forwarded_from", (object?)forwardedFrom ?? DBNull.Value);
        var seqParam = new NpgsqlParameter("p_sequence", DbType.Int64) { Direction = ParameterDirection.InputOutput, Value = 0L };
        cmd.Parameters.Add(seqParam);
        await cmd.ExecuteNonQueryAsync(ct);
        return Convert.ToInt64(seqParam.Value);
    }

    public async Task ToggleStarMessageAsync(int messageId, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("CALL sp_toggle_star_message(@p_message_id)", conn);
        cmd.Parameters.AddWithValue("p_message_id", messageId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task DeleteChatMessageAsync(int messageId, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("CALL sp_delete_chat_message(@p_message_id)", conn);
        cmd.Parameters.AddWithValue("p_message_id", messageId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task ClearChatMessagesAsync(int chatId, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("CALL sp_clear_chat_messages(@p_chat_id)", conn);
        cmd.Parameters.AddWithValue("p_chat_id", chatId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task DeleteChatAsync(int chatId, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("CALL sp_delete_chat(@p_chat_id)", conn);
        cmd.Parameters.AddWithValue("p_chat_id", chatId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task AddAttachmentAndAnalysisAsync(int attId, int analysisId, int msgId, string fileName, string contentType, long size, string url, DocumentUnderstanding doc, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("CALL sp_add_attachment_and_analysis(@p_att_id, @p_analysis_id, @p_message_id, @p_file_name, @p_content_type, @p_size_bytes, @p_storage_url, @p_summary, @p_detailed, @p_key_points::jsonb, @p_actions::jsonb, @p_model)", conn);
        cmd.Parameters.AddWithValue("p_att_id", attId);
        cmd.Parameters.AddWithValue("p_analysis_id", analysisId);
        cmd.Parameters.AddWithValue("p_message_id", msgId);
        cmd.Parameters.AddWithValue("p_file_name", fileName);
        cmd.Parameters.AddWithValue("p_content_type", contentType);
        cmd.Parameters.AddWithValue("p_size_bytes", size);
        cmd.Parameters.AddWithValue("p_storage_url", url);
        cmd.Parameters.AddWithValue("p_summary", doc.Summary);
        cmd.Parameters.AddWithValue("p_detailed", doc.DetailedAnalysis);
        cmd.Parameters.AddWithValue("p_key_points", JsonSerializer.Serialize(doc.KeyPoints));
        cmd.Parameters.AddWithValue("p_actions", JsonSerializer.Serialize(doc.SuggestedActions));
        cmd.Parameters.AddWithValue("p_model", "bob-v1");
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task UpdateTaskAsync(int taskId, string? status, string? description, int? assigneeId, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("CALL sp_update_task(@p_id, @p_status::task_status, @p_description, @p_assignee_id)", conn);
        cmd.Parameters.AddWithValue("p_id", taskId);
        cmd.Parameters.AddWithValue("p_status", (object?)status ?? DBNull.Value);
        cmd.Parameters.AddWithValue("p_description", (object?)description ?? DBNull.Value);
        cmd.Parameters.AddWithValue("p_assignee_id", (object?)assigneeId ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
