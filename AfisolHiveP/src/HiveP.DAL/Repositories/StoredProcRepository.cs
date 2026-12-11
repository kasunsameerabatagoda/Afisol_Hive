using System.Data;
using System.Data.Common;
using System.Text.Json;
using HiveP.Application.DTOs;
using HiveP.Domain.Entities;
using HiveP.Domain.Enums;
using Microsoft.Data.SqlClient;
using Npgsql;

namespace HiveP.DAL.Repositories;

/// <summary>
/// Data Access Layer (DAL) — executes Stored Procedures & Functions via Npgsql (PostgreSQL) or SqlClient (SQL Server).
/// </summary>
public sealed class StoredProcRepository
{
    private readonly string _connectionString;
    private readonly bool _useSqlServer;

    public StoredProcRepository(string connectionString, bool useSqlServer = false)
    {
        _connectionString = connectionString;
        _useSqlServer = useSqlServer;
    }

    private async Task<DbConnection> OpenAsync(CancellationToken ct)
    {
        DbConnection conn = _useSqlServer
            ? new SqlConnection(_connectionString)
            : new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        return conn;
    }

    private DbCommand CreateCommand(DbConnection conn, string pgSql, string sqlProcName)
    {
        var cmd = conn.CreateCommand();
        if (_useSqlServer)
        {
            cmd.CommandText = sqlProcName;
            cmd.CommandType = CommandType.StoredProcedure;
        }
        else
        {
            cmd.CommandText = pgSql;
            cmd.CommandType = CommandType.Text;
        }
        return cmd;
    }

    private static void AddParam(DbCommand cmd, string name, object? value)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = name;
        p.Value = value ?? DBNull.Value;
        cmd.Parameters.Add(p);
    }

    public async Task<User?> GetUserByEmailAsync(string email, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(
            conn,
            "SELECT id, username, full_name, email, role::text, is_agent FROM fn_get_user_by_email(@p_email)",
            "dbo.sp_get_user_by_email");
        AddParam(cmd, _useSqlServer ? "@p_email" : "p_email", email);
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
        await using var cmd = CreateCommand(
            conn,
            "SELECT id, type::text, name, updated_at FROM fn_get_user_chats(@p_user_id)",
            "dbo.sp_get_user_chats");
        AddParam(cmd, _useSqlServer ? "@p_user_id" : "p_user_id", userId);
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
        await using var cmd = CreateCommand(
            conn,
            "CALL sp_create_chat(@p_chat_id, @p_type::chat_type, @p_name, @p_creator_id, @p_member_ids)",
            "dbo.sp_create_chat");
        var prefix = _useSqlServer ? "@" : "";
        AddParam(cmd, prefix + "p_chat_id", chatId);
        AddParam(cmd, prefix + "p_type", type.ToString());
        AddParam(cmd, prefix + "p_name", name);
        AddParam(cmd, prefix + "p_creator_id", creatorId);
        if (_useSqlServer)
            AddParam(cmd, "@p_member_ids_json", JsonSerializer.Serialize(memberIds));
        else
            AddParam(cmd, "p_member_ids", memberIds);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<long> AddChatMessageAsync(int msgId, int chatId, int senderId, MessageType type, string content, int? replyToId = null, string? forwardedFrom = null, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(
            conn,
            "CALL sp_add_chat_message(@p_id, @p_chat_id, @p_sender_id, @p_type::chat_message_type, @p_content, @p_reply_to_id, @p_forwarded_from, @p_sequence)",
            "dbo.sp_add_chat_message");
        var prefix = _useSqlServer ? "@" : "";
        AddParam(cmd, prefix + "p_id", msgId);
        AddParam(cmd, prefix + "p_chat_id", chatId);
        AddParam(cmd, prefix + "p_sender_id", senderId);
        AddParam(cmd, prefix + "p_type", type.ToString());
        AddParam(cmd, prefix + "p_content", content);
        AddParam(cmd, prefix + "p_reply_to_id", replyToId);
        AddParam(cmd, prefix + "p_forwarded_from", forwardedFrom);
        DbParameter seqParam = _useSqlServer
            ? new SqlParameter("@p_sequence", SqlDbType.BigInt) { Direction = ParameterDirection.InputOutput, Value = 0L }
            : new NpgsqlParameter("p_sequence", DbType.Int64) { Direction = ParameterDirection.InputOutput, Value = 0L };
        cmd.Parameters.Add(seqParam);
        await cmd.ExecuteNonQueryAsync(ct);
        return Convert.ToInt64(seqParam.Value);
    }

    public async Task ToggleStarMessageAsync(int messageId, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(conn, "CALL sp_toggle_star_message(@p_message_id)", "dbo.sp_toggle_star_message");
        AddParam(cmd, _useSqlServer ? "@p_message_id" : "p_message_id", messageId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task DeleteChatMessageAsync(int messageId, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(conn, "CALL sp_delete_chat_message(@p_message_id)", "dbo.sp_delete_chat_message");
        AddParam(cmd, _useSqlServer ? "@p_message_id" : "p_message_id", messageId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task ClearChatMessagesAsync(int chatId, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(conn, "CALL sp_clear_chat_messages(@p_chat_id)", "dbo.sp_clear_chat_messages");
        AddParam(cmd, _useSqlServer ? "@p_chat_id" : "p_chat_id", chatId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task DeleteChatAsync(int chatId, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(conn, "CALL sp_delete_chat(@p_chat_id)", "dbo.sp_delete_chat");
        AddParam(cmd, _useSqlServer ? "@p_chat_id" : "p_chat_id", chatId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task AddAttachmentAndAnalysisAsync(int attId, int analysisId, int msgId, string fileName, string contentType, long size, string url, DocumentUnderstanding doc, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(
            conn,
            "CALL sp_add_attachment_and_analysis(@p_att_id, @p_analysis_id, @p_message_id, @p_file_name, @p_content_type, @p_size_bytes, @p_storage_url, @p_summary, @p_detailed, @p_key_points::jsonb, @p_actions::jsonb, @p_model)",
            "dbo.sp_add_attachment_and_analysis");
        var prefix = _useSqlServer ? "@" : "";
        AddParam(cmd, prefix + "p_att_id", attId);
        AddParam(cmd, prefix + "p_analysis_id", analysisId);
        AddParam(cmd, prefix + "p_message_id", msgId);
        AddParam(cmd, prefix + "p_file_name", fileName);
        AddParam(cmd, prefix + "p_content_type", contentType);
        AddParam(cmd, prefix + "p_size_bytes", size);
        AddParam(cmd, prefix + "p_storage_url", url);
        AddParam(cmd, prefix + "p_summary", doc.Summary);
        AddParam(cmd, prefix + "p_detailed", doc.DetailedAnalysis);
        AddParam(cmd, prefix + "p_key_points", JsonSerializer.Serialize(doc.KeyPoints));
        AddParam(cmd, prefix + "p_actions", JsonSerializer.Serialize(doc.SuggestedActions));
        AddParam(cmd, prefix + "p_model", "bob-v1");
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task UpdateTaskAsync(int taskId, string? status, string? description, int? assigneeId, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(
            conn,
            "CALL sp_update_task(@p_id, @p_status::task_status, @p_description, @p_assignee_id)",
            "dbo.sp_update_task");
        var prefix = _useSqlServer ? "@" : "";
        AddParam(cmd, prefix + "p_id", taskId);
        AddParam(cmd, prefix + "p_status", status);
        AddParam(cmd, prefix + "p_description", description);
        AddParam(cmd, prefix + "p_assignee_id", assigneeId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<AgentDefinition>> GetAgentsAsync(CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(
            conn,
            @"SELECT ""Id"", ""Name"", ""AgentType"", ""OwnerName"", ""Description"", ""Provider"", ""EndpointUrl"", ""IsEnabled"" FROM public.fn_get_agents()",
            "dbo.sp_get_agents");

        var list = new List<AgentDefinition>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new AgentDefinition
            {
                Id = r.GetInt32(0),
                Name = r.IsDBNull(1) ? string.Empty : r.GetString(1),
                AgentType = r.IsDBNull(2) ? "System Agent" : r.GetString(2),
                OwnerName = r.IsDBNull(3) ? string.Empty : r.GetString(3),
                Description = r.IsDBNull(4) ? string.Empty : r.GetString(4),
                Provider = r.IsDBNull(5) ? string.Empty : r.GetString(5),
                EndpointUrl = r.IsDBNull(6) ? string.Empty : r.GetString(6),
                IsEnabled = !r.IsDBNull(7) && r.GetBoolean(7)
            });
        }
        return list;
    }

    public async Task<AgentDefinition> UpsertAgentAsync(AgentDefinition agent, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(
            conn,
            "SELECT public.fn_upsert_agent(@p_id, @p_name, @p_agent_type, @p_owner_name, @p_description, @p_provider, @p_endpoint_url, @p_is_enabled)",
            "dbo.sp_upsert_agent");
        var prefix = _useSqlServer ? "@" : "";
        AddParam(cmd, prefix + "p_id", agent.Id);
        AddParam(cmd, prefix + "p_name", agent.Name);
        AddParam(cmd, prefix + "p_agent_type", agent.AgentType);
        AddParam(cmd, prefix + "p_owner_name", agent.OwnerName);
        AddParam(cmd, prefix + "p_description", agent.Description);
        AddParam(cmd, prefix + "p_provider", agent.Provider);
        AddParam(cmd, prefix + "p_endpoint_url", agent.EndpointUrl);
        AddParam(cmd, prefix + "p_is_enabled", agent.IsEnabled);

        var result = await cmd.ExecuteScalarAsync(ct);
        if (result is not null && result != DBNull.Value)
            agent.Id = Convert.ToInt32(result);
        return agent;
    }

    public async Task DeleteAgentAsync(int id, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(
            conn,
            "CALL public.sp_delete_agent(@p_id)",
            "dbo.sp_delete_agent");
        AddParam(cmd, _useSqlServer ? "@p_id" : "p_id", id);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static AgentAccessKey MapAccessKey(DbDataReader r) => new()
    {
        Id = r.GetInt32(0),
        AgentId = r.GetInt32(1),
        AgentName = r.IsDBNull(2) ? string.Empty : r.GetString(2),
        AgentDescription = r.IsDBNull(3) ? string.Empty : r.GetString(3),
        KeyName = r.IsDBNull(4) ? string.Empty : r.GetString(4),
        TokenPreview = r.IsDBNull(5) ? string.Empty : r.GetString(5),
        SecretKey = null,
        CreatedAt = r.IsDBNull(6) ? string.Empty : r.GetString(6),
        ExpiresAt = r.IsDBNull(7) ? string.Empty : r.GetString(7),
        Status = r.IsDBNull(8) ? "Active" : r.GetString(8)
    };

    public async Task<IReadOnlyList<AgentAccessKey>> GetAccessKeysAsync(CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(
            conn,
            @"SELECT ""Id"", ""AgentId"", ""AgentName"", ""AgentDescription"", ""KeyName"", ""TokenPreview"", ""CreatedAt"", ""ExpiresAt"", ""Status"" FROM public.fn_get_access_keys()",
            "dbo.sp_get_access_keys");

        var list = new List<AgentAccessKey>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(MapAccessKey(r));
        }
        return list;
    }

    public async Task<AgentAccessKey?> UpsertAccessKeyAsync(
        int id,
        int agentId,
        string agentName,
        string agentDescription,
        string keyName,
        string? tokenPreview,
        string? secretKey,
        string createdAt,
        string expiresAt,
        string status,
        CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(
            conn,
            @"SELECT ""Id"", ""AgentId"", ""AgentName"", ""AgentDescription"", ""KeyName"", ""TokenPreview"", ""CreatedAt"", ""ExpiresAt"", ""Status"" FROM public.fn_upsert_access_key(@p_id, @p_agent_id, @p_agent_name, @p_agent_description, @p_key_name, @p_token_preview, @p_secret_key, @p_created_at, @p_expires_at, @p_status)",
            "dbo.sp_upsert_access_key");
        var prefix = _useSqlServer ? "@" : "";
        AddParam(cmd, prefix + "p_id", id);
        AddParam(cmd, prefix + "p_agent_id", agentId);
        AddParam(cmd, prefix + "p_agent_name", agentName);
        AddParam(cmd, prefix + "p_agent_description", agentDescription);
        AddParam(cmd, prefix + "p_key_name", keyName);
        AddParam(cmd, prefix + "p_token_preview", tokenPreview);
        AddParam(cmd, prefix + "p_secret_key", secretKey);
        AddParam(cmd, prefix + "p_created_at", createdAt);
        AddParam(cmd, prefix + "p_expires_at", expiresAt);
        AddParam(cmd, prefix + "p_status", status);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return MapAccessKey(r);
    }

    public async Task<bool> RevokeAccessKeyAsync(int id, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        if (_useSqlServer)
        {
            await using var cmd = CreateCommand(conn, string.Empty, "dbo.sp_revoke_access_key");
            AddParam(cmd, "@p_id", id);
            var affected = await cmd.ExecuteScalarAsync(ct);
            return affected is not null && affected != DBNull.Value && Convert.ToInt32(affected) > 0;
        }

        await using (var checkCmd = CreateCommand(
            conn,
            @"SELECT EXISTS (SELECT 1 FROM public.fn_get_access_keys() WHERE ""Id"" = @p_id)",
            string.Empty))
        {
            AddParam(checkCmd, "p_id", id);
            var existsObj = await checkCmd.ExecuteScalarAsync(ct);
            if (existsObj is not bool exists || !exists) return false;
        }

        await using var callCmd = CreateCommand(conn, "CALL public.sp_revoke_access_key(@p_id)", string.Empty);
        AddParam(callCmd, "p_id", id);
        await callCmd.ExecuteNonQueryAsync(ct);
        return true;
    }

    public async Task<bool> DeleteAccessKeyAsync(int id, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        if (_useSqlServer)
        {
            await using var cmd = CreateCommand(conn, string.Empty, "dbo.sp_delete_access_key");
            AddParam(cmd, "@p_id", id);
            var affected = await cmd.ExecuteScalarAsync(ct);
            return affected is not null && affected != DBNull.Value && Convert.ToInt32(affected) > 0;
        }

        await using (var checkCmd = CreateCommand(
            conn,
            @"SELECT EXISTS (SELECT 1 FROM public.fn_get_access_keys() WHERE ""Id"" = @p_id)",
            string.Empty))
        {
            AddParam(checkCmd, "p_id", id);
            var existsObj = await checkCmd.ExecuteScalarAsync(ct);
            if (existsObj is not bool exists || !exists) return false;
        }

        await using var callCmd = CreateCommand(conn, "CALL public.sp_delete_access_key(@p_id)", string.Empty);
        AddParam(callCmd, "p_id", id);
        await callCmd.ExecuteNonQueryAsync(ct);
        return true;
    }

    private static McpServerDefinition MapMcpServer(DbDataReader r) => new()
    {
        Id = r.GetInt32(0),
        Name = r.IsDBNull(1) ? string.Empty : r.GetString(1),
        Transport = r.IsDBNull(2) ? "Streamable HTTP" : r.GetString(2),
        EndpointOrCommand = r.IsDBNull(3) ? string.Empty : r.GetString(3),
        AccessKeyId = r.IsDBNull(4) ? null : r.GetInt32(4),
        AccessKeyName = r.IsDBNull(5) ? "None" : r.GetString(5),
        DefaultModule = r.IsDBNull(6) ? "tasks" : r.GetString(6),
        TimeoutSeconds = r.IsDBNull(7) ? 30 : r.GetInt32(7),
        Status = r.IsDBNull(8) ? "Disconnected" : r.GetString(8),
        HealthStatus = r.IsDBNull(9) ? "Not verified" : r.GetString(9),
        LastSyncedAt = r.IsDBNull(10) ? string.Empty : r.GetString(10),
        Description = r.IsDBNull(11) ? string.Empty : r.GetString(11),
        AllowedAgentsCsv = r.IsDBNull(12) ? string.Empty : r.GetString(12),
        ToolCount = r.IsDBNull(13) ? 0 : r.GetInt32(13),
        CreatedAt = r.IsDBNull(14) ? string.Empty : r.GetString(14),
        UpdatedAt = r.IsDBNull(15) ? string.Empty : r.GetString(15)
    };

    private static McpToolDefinition MapMcpTool(DbDataReader r) => new()
    {
        Id = r.GetInt32(0),
        ServerId = r.IsDBNull(1) ? null : r.GetInt32(1),
        ToolName = r.IsDBNull(2) ? string.Empty : r.GetString(2),
        SourceType = r.IsDBNull(3) ? "Custom Webhook Tool" : r.GetString(3),
        SourceName = r.IsDBNull(4) ? "Custom Webhook Tool" : r.GetString(4),
        ModuleKey = r.IsDBNull(5) ? "tasks" : r.GetString(5),
        RequiredCapability = r.IsDBNull(6) ? "executeTools" : r.GetString(6),
        ApprovalPolicy = r.IsDBNull(7) ? "Require User Confirmation in Chat" : r.GetString(7),
        InputSchemaJson = r.IsDBNull(8) ? "{}" : r.GetString(8),
        Description = r.IsDBNull(9) ? string.Empty : r.GetString(9),
        IsSystemTool = !r.IsDBNull(10) && r.GetBoolean(10),
        Enabled = !r.IsDBNull(11) && r.GetBoolean(11),
        AssignedAgentsCsv = r.IsDBNull(12) ? string.Empty : r.GetString(12),
        CreatedAt = r.IsDBNull(13) ? string.Empty : r.GetString(13),
        UpdatedAt = r.IsDBNull(14) ? string.Empty : r.GetString(14)
    };

    public async Task<IReadOnlyList<McpServerDefinition>> GetMcpServersAsync(CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(
            conn,
            @"SELECT ""Id"", ""Name"", ""Transport"", ""EndpointOrCommand"", ""AccessKeyId"", ""AccessKeyName"", ""DefaultModule"", ""TimeoutSeconds"", ""Status"", ""HealthStatus"", ""LastSyncedAt"", ""Description"", ""AllowedAgents"", ""ToolCount"", ""CreatedAt"", ""UpdatedAt"" FROM public.fn_get_mcp_servers()",
            "dbo.sp_get_mcp_servers");

        var list = new List<McpServerDefinition>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(MapMcpServer(r));
        }
        return list;
    }

    public async Task<McpServerDefinition?> UpsertMcpServerAsync(McpServerDefinition server, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(
            conn,
            @"SELECT ""Id"", ""Name"", ""Transport"", ""EndpointOrCommand"", ""AccessKeyId"", ""AccessKeyName"", ""DefaultModule"", ""TimeoutSeconds"", ""Status"", ""HealthStatus"", ""LastSyncedAt"", ""Description"", ""AllowedAgents"", ""ToolCount"", ""CreatedAt"", ""UpdatedAt"" FROM public.fn_upsert_mcp_server(@p_id, @p_name, @p_transport, @p_endpoint_or_command, @p_access_key_id, @p_default_module, @p_timeout_seconds, @p_status, @p_description, @p_allowed_agents)",
            "dbo.sp_upsert_mcp_server");
        var prefix = _useSqlServer ? "@" : "";
        AddParam(cmd, prefix + "p_id", server.Id);
        AddParam(cmd, prefix + "p_name", server.Name);
        AddParam(cmd, prefix + "p_transport", server.Transport);
        AddParam(cmd, prefix + "p_endpoint_or_command", server.EndpointOrCommand);
        AddParam(cmd, prefix + "p_access_key_id", server.AccessKeyId);
        AddParam(cmd, prefix + "p_default_module", server.DefaultModule);
        AddParam(cmd, prefix + "p_timeout_seconds", server.TimeoutSeconds);
        AddParam(cmd, prefix + "p_status", server.Status);
        AddParam(cmd, prefix + "p_description", server.Description);
        AddParam(cmd, prefix + "p_allowed_agents", server.AllowedAgentsCsv);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return MapMcpServer(r);
    }

    public async Task<bool> UpdateMcpServerHealthAsync(int id, string status, string healthStatus, string lastSyncedAt, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        if (_useSqlServer)
        {
            await using var cmd = CreateCommand(conn, string.Empty, "dbo.sp_update_mcp_server_health");
            AddParam(cmd, "@p_id", id);
            AddParam(cmd, "@p_status", status);
            AddParam(cmd, "@p_health_status", healthStatus);
            AddParam(cmd, "@p_last_synced_at", lastSyncedAt);
            var affected = await cmd.ExecuteScalarAsync(ct);
            return affected is not null && affected != DBNull.Value && Convert.ToInt32(affected) > 0;
        }

        await using (var checkCmd = CreateCommand(
            conn,
            @"SELECT EXISTS (SELECT 1 FROM public.fn_get_mcp_servers() WHERE ""Id"" = @p_id)",
            string.Empty))
        {
            AddParam(checkCmd, "p_id", id);
            var existsObj = await checkCmd.ExecuteScalarAsync(ct);
            if (existsObj is not bool exists || !exists) return false;
        }

        await using var callCmd = CreateCommand(conn, "CALL public.sp_update_mcp_server_health(@p_id, @p_status, @p_health_status, @p_last_synced_at)", string.Empty);
        AddParam(callCmd, "p_id", id);
        AddParam(callCmd, "p_status", status);
        AddParam(callCmd, "p_health_status", healthStatus);
        AddParam(callCmd, "p_last_synced_at", lastSyncedAt);
        await callCmd.ExecuteNonQueryAsync(ct);
        return true;
    }

    public async Task<bool> DeleteMcpServerAsync(int id, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        if (_useSqlServer)
        {
            await using var cmd = CreateCommand(conn, string.Empty, "dbo.sp_delete_mcp_server");
            AddParam(cmd, "@p_id", id);
            var affected = await cmd.ExecuteScalarAsync(ct);
            return affected is not null && affected != DBNull.Value && Convert.ToInt32(affected) > 0;
        }

        await using (var checkCmd = CreateCommand(
            conn,
            @"SELECT EXISTS (SELECT 1 FROM public.fn_get_mcp_servers() WHERE ""Id"" = @p_id)",
            string.Empty))
        {
            AddParam(checkCmd, "p_id", id);
            var existsObj = await checkCmd.ExecuteScalarAsync(ct);
            if (existsObj is not bool exists || !exists) return false;
        }

        await using var callCmd = CreateCommand(conn, "CALL public.sp_delete_mcp_server(@p_id)", string.Empty);
        AddParam(callCmd, "p_id", id);
        await callCmd.ExecuteNonQueryAsync(ct);
        return true;
    }

    public async Task<IReadOnlyList<McpToolDefinition>> GetMcpToolsAsync(CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(
            conn,
            @"SELECT ""Id"", ""ServerId"", ""ToolName"", ""SourceType"", ""SourceName"", ""ModuleKey"", ""RequiredCapability"", ""ApprovalPolicy"", ""InputSchemaJson"", ""Description"", ""IsSystemTool"", ""Enabled"", ""AssignedAgents"", ""CreatedAt"", ""UpdatedAt"" FROM public.fn_get_mcp_tools()",
            "dbo.sp_get_mcp_tools");

        var list = new List<McpToolDefinition>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(MapMcpTool(r));
        }
        return list;
    }

    public async Task<McpToolDefinition?> UpsertMcpToolAsync(McpToolDefinition tool, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(
            conn,
            @"SELECT ""Id"", ""ServerId"", ""ToolName"", ""SourceType"", ""SourceName"", ""ModuleKey"", ""RequiredCapability"", ""ApprovalPolicy"", ""InputSchemaJson"", ""Description"", ""IsSystemTool"", ""Enabled"", ""AssignedAgents"", ""CreatedAt"", ""UpdatedAt"" FROM public.fn_upsert_mcp_tool(@p_id, @p_server_id, @p_tool_name, @p_source_type, @p_source_name, @p_module_key, @p_required_capability, @p_approval_policy, @p_input_schema_json, @p_description, @p_enabled)",
            "dbo.sp_upsert_mcp_tool");
        var prefix = _useSqlServer ? "@" : "";
        AddParam(cmd, prefix + "p_id", tool.Id);
        AddParam(cmd, prefix + "p_server_id", tool.ServerId);
        AddParam(cmd, prefix + "p_tool_name", tool.ToolName);
        AddParam(cmd, prefix + "p_source_type", tool.SourceType);
        AddParam(cmd, prefix + "p_source_name", tool.SourceName);
        AddParam(cmd, prefix + "p_module_key", tool.ModuleKey);
        AddParam(cmd, prefix + "p_required_capability", tool.RequiredCapability);
        AddParam(cmd, prefix + "p_approval_policy", tool.ApprovalPolicy);
        AddParam(cmd, prefix + "p_input_schema_json", tool.InputSchemaJson);
        AddParam(cmd, prefix + "p_description", tool.Description);
        AddParam(cmd, prefix + "p_enabled", tool.Enabled);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return MapMcpTool(r);
    }

    public async Task SetToolAgentBindingsAsync(int toolId, IEnumerable<int> agentIds, CancellationToken ct = default)
    {
        var csv = string.Join(",", agentIds.Where(x => x > 0).Distinct());
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(
            conn,
            "CALL public.sp_set_tool_agent_bindings(@p_tool_id, @p_agent_ids_csv)",
            "dbo.sp_set_tool_agent_bindings");
        var prefix = _useSqlServer ? "@" : "";
        AddParam(cmd, prefix + "p_tool_id", toolId);
        AddParam(cmd, prefix + "p_agent_ids_csv", csv);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<bool> DeleteMcpToolAsync(int id, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        if (_useSqlServer)
        {
            await using var cmd = CreateCommand(conn, string.Empty, "dbo.sp_delete_mcp_tool");
            AddParam(cmd, "@p_id", id);
            try
            {
                var affected = await cmd.ExecuteScalarAsync(ct);
                return affected is not null && affected != DBNull.Value && Convert.ToInt32(affected) > 0;
            }
            catch (SqlException ex) when (ex.Message.Contains("cannot be deleted", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(ex.Message, ex);
            }
        }

        await using (var checkCmd = CreateCommand(
            conn,
            @"SELECT EXISTS (SELECT 1 FROM public.fn_get_mcp_tools() WHERE ""Id"" = @p_id)",
            string.Empty))
        {
            AddParam(checkCmd, "p_id", id);
            var existsObj = await checkCmd.ExecuteScalarAsync(ct);
            if (existsObj is not bool exists || !exists) return false;
        }

        await using var callCmd = CreateCommand(conn, "CALL public.sp_delete_mcp_tool(@p_id)", string.Empty);
        AddParam(callCmd, "p_id", id);
        try
        {
            await callCmd.ExecuteNonQueryAsync(ct);
            return true;
        }
        catch (PostgresException ex) when (ex.SqlState == "P0001")
        {
            throw new InvalidOperationException(ex.MessageText, ex);
        }
    }

    private static ConnectorApiDefinition MapConnectorApi(DbDataReader r) => new()
    {
        Id = r.GetInt32(0),
        Name = r.IsDBNull(1) ? string.Empty : r.GetString(1),
        Protocol = r.IsDBNull(2) ? "REST JSON" : r.GetString(2),
        BaseUrl = r.IsDBNull(3) ? string.Empty : r.GetString(3),
        AuthType = r.IsDBNull(4) ? "None" : r.GetString(4),
        AccessKeyId = r.IsDBNull(5) ? null : r.GetInt32(5),
        AccessKeyName = r.IsDBNull(6) ? "None" : r.GetString(6),
        SecretCiphertext = null,
        HasSecret = !r.IsDBNull(7) && r.GetBoolean(7),
        AccessMode = r.IsDBNull(8) ? "Read-Only GET" : r.GetString(8),
        ModuleKey = r.IsDBNull(9) ? "tasks" : r.GetString(9),
        AllowedAgentsJson = r.IsDBNull(10) ? "[]" : r.GetString(10),
        TimeoutSeconds = r.IsDBNull(11) ? 30 : r.GetInt32(11),
        HeadersJson = r.IsDBNull(12) ? "{}" : r.GetString(12),
        Status = r.IsDBNull(13) ? "Healthy" : r.GetString(13),
        HealthStatus = r.IsDBNull(14) ? "Not verified" : r.GetString(14),
        Description = r.IsDBNull(15) ? string.Empty : r.GetString(15),
        CreatedAt = r.IsDBNull(16) ? string.Empty : r.GetString(16),
        UpdatedAt = r.IsDBNull(17) ? string.Empty : r.GetString(17)
    };

    private static ConnectorDataSourceDefinition MapConnectorDataSource(DbDataReader r) => new()
    {
        Id = r.GetInt32(0),
        Name = r.IsDBNull(1) ? string.Empty : r.GetString(1),
        Mode = r.IsDBNull(2) ? "DB-to-DB Sync" : r.GetString(2),
        ModuleKey = r.IsDBNull(3) ? "finance" : r.GetString(3),
        Status = r.IsDBNull(4) ? "Healthy" : r.GetString(4),
        SourceEngine = r.IsDBNull(5) ? "PostgreSQL" : r.GetString(5),
        SourceHost = r.IsDBNull(6) ? string.Empty : r.GetString(6),
        SourcePort = r.IsDBNull(7) ? 5432 : r.GetInt32(7),
        SourceDatabase = r.IsDBNull(8) ? string.Empty : r.GetString(8),
        SourceUsername = r.IsDBNull(9) ? string.Empty : r.GetString(9),
        SourcePasswordCiphertext = null,
        HasSourcePassword = !r.IsDBNull(10) && r.GetBoolean(10),
        SslMode = r.IsDBNull(11) ? "Require" : r.GetString(11),
        AllowedAgentsJson = r.IsDBNull(12) ? "[]" : r.GetString(12),
        TargetDestination = r.IsDBNull(13) ? "AFISOL Hive DB" : r.GetString(13),
        TargetEngine = r.IsDBNull(14) ? "PostgreSQL" : r.GetString(14),
        TargetHost = r.IsDBNull(15) ? string.Empty : r.GetString(15),
        TargetPort = r.IsDBNull(16) ? 1433 : r.GetInt32(16),
        TargetDatabase = r.IsDBNull(17) ? string.Empty : r.GetString(17),
        TargetUsername = r.IsDBNull(18) ? string.Empty : r.GetString(18),
        TargetPasswordCiphertext = null,
        HasTargetPassword = !r.IsDBNull(19) && r.GetBoolean(19),
        SyncMode = r.IsDBNull(20) ? "Incremental Watermark" : r.GetString(20),
        Schedule = r.IsDBNull(21) ? "Manual" : r.GetString(21),
        LastSyncStatus = r.IsDBNull(22) ? "Never synced" : r.GetString(22),
        RowsSynced = r.IsDBNull(23) ? 0 : r.GetInt64(23),
        CreatedAt = r.IsDBNull(24) ? string.Empty : r.GetString(24),
        UpdatedAt = r.IsDBNull(25) ? string.Empty : r.GetString(25)
    };

    public async Task<IReadOnlyList<ConnectorApiDefinition>> GetConnectorApisAsync(CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(
            conn,
            @"SELECT ""Id"", ""Name"", ""Protocol"", ""BaseUrl"", ""AuthType"", ""AccessKeyId"", ""AccessKeyName"", ""HasSecret"", ""AccessMode"", ""ModuleKey"", ""AllowedAgentsJson"", ""TimeoutSeconds"", ""HeadersJson"", ""Status"", ""HealthStatus"", ""Description"", ""CreatedAt"", ""UpdatedAt"" FROM public.fn_get_connector_apis()",
            "dbo.sp_get_connector_apis");

        var list = new List<ConnectorApiDefinition>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(MapConnectorApi(r));
        }
        return list;
    }

    public async Task<ConnectorApiDefinition?> UpsertConnectorApiAsync(ConnectorApiDefinition api, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(
            conn,
            @"SELECT ""Id"", ""Name"", ""Protocol"", ""BaseUrl"", ""AuthType"", ""AccessKeyId"", ""AccessKeyName"", ""HasSecret"", ""AccessMode"", ""ModuleKey"", ""AllowedAgentsJson"", ""TimeoutSeconds"", ""HeadersJson"", ""Status"", ""HealthStatus"", ""Description"", ""CreatedAt"", ""UpdatedAt"" FROM public.fn_upsert_connector_api(@p_id, @p_name, @p_protocol, @p_base_url, @p_auth_type, @p_access_key_id, @p_secret_ciphertext, @p_access_mode, @p_module_key, @p_allowed_agents_json, @p_timeout_seconds, @p_headers_json, @p_status, @p_description)",
            "dbo.sp_upsert_connector_api");
        var prefix = _useSqlServer ? "@" : "";
        AddParam(cmd, prefix + "p_id", api.Id);
        AddParam(cmd, prefix + "p_name", api.Name);
        AddParam(cmd, prefix + "p_protocol", api.Protocol);
        AddParam(cmd, prefix + "p_base_url", api.BaseUrl);
        AddParam(cmd, prefix + "p_auth_type", api.AuthType);
        AddParam(cmd, prefix + "p_access_key_id", api.AccessKeyId);
        AddParam(cmd, prefix + "p_secret_ciphertext", api.SecretCiphertext);
        AddParam(cmd, prefix + "p_access_mode", api.AccessMode);
        AddParam(cmd, prefix + "p_module_key", api.ModuleKey);
        AddParam(cmd, prefix + "p_allowed_agents_json", api.AllowedAgentsJson);
        AddParam(cmd, prefix + "p_timeout_seconds", api.TimeoutSeconds);
        AddParam(cmd, prefix + "p_headers_json", api.HeadersJson);
        AddParam(cmd, prefix + "p_status", api.Status);
        AddParam(cmd, prefix + "p_description", api.Description);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return MapConnectorApi(r);
    }

    public async Task<bool> UpdateConnectorApiHealthAsync(int id, string status, string healthStatus, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        if (_useSqlServer)
        {
            await using var cmd = CreateCommand(conn, string.Empty, "dbo.sp_update_connector_api_health");
            AddParam(cmd, "@p_id", id);
            AddParam(cmd, "@p_status", status);
            AddParam(cmd, "@p_health_status", healthStatus);
            var affected = await cmd.ExecuteScalarAsync(ct);
            return affected is not null && affected != DBNull.Value && Convert.ToInt32(affected) > 0;
        }

        await using (var checkCmd = CreateCommand(
            conn,
            @"SELECT EXISTS (SELECT 1 FROM public.fn_get_connector_apis() WHERE ""Id"" = @p_id)",
            string.Empty))
        {
            AddParam(checkCmd, "p_id", id);
            var existsObj = await checkCmd.ExecuteScalarAsync(ct);
            if (existsObj is not bool exists || !exists) return false;
        }

        await using var callCmd = CreateCommand(conn, "CALL public.sp_update_connector_api_health(@p_id, @p_status, @p_health_status)", string.Empty);
        AddParam(callCmd, "p_id", id);
        AddParam(callCmd, "p_status", status);
        AddParam(callCmd, "p_health_status", healthStatus);
        await callCmd.ExecuteNonQueryAsync(ct);
        return true;
    }

    public async Task<string?> GetConnectorApiSecretAsync(int id, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(
            conn,
            "SELECT public.fn_get_connector_api_secret(@p_id)",
            "dbo.sp_get_connector_api_secret");
        AddParam(cmd, _useSqlServer ? "@p_id" : "p_id", id);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is null || result == DBNull.Value ? null : Convert.ToString(result);
    }

    public async Task<bool> DeleteConnectorApiAsync(int id, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        if (_useSqlServer)
        {
            await using var cmd = CreateCommand(conn, string.Empty, "dbo.sp_delete_connector_api");
            AddParam(cmd, "@p_id", id);
            var affected = await cmd.ExecuteScalarAsync(ct);
            return affected is not null && affected != DBNull.Value && Convert.ToInt32(affected) > 0;
        }

        await using (var checkCmd = CreateCommand(
            conn,
            @"SELECT EXISTS (SELECT 1 FROM public.fn_get_connector_apis() WHERE ""Id"" = @p_id)",
            string.Empty))
        {
            AddParam(checkCmd, "p_id", id);
            var existsObj = await checkCmd.ExecuteScalarAsync(ct);
            if (existsObj is not bool exists || !exists) return false;
        }

        await using var callCmd = CreateCommand(conn, "CALL public.sp_delete_connector_api(@p_id)", string.Empty);
        AddParam(callCmd, "p_id", id);
        await callCmd.ExecuteNonQueryAsync(ct);
        return true;
    }

    public async Task<IReadOnlyList<ConnectorDataSourceDefinition>> GetConnectorDataSourcesAsync(CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(
            conn,
            @"SELECT ""Id"", ""Name"", ""Mode"", ""ModuleKey"", ""Status"", ""SourceEngine"", ""SourceHost"", ""SourcePort"", ""SourceDatabase"", ""SourceUsername"", ""HasSourcePassword"", ""SslMode"", ""AllowedAgentsJson"", ""TargetDestination"", ""TargetEngine"", ""TargetHost"", ""TargetPort"", ""TargetDatabase"", ""TargetUsername"", ""HasTargetPassword"", ""SyncMode"", ""Schedule"", ""LastSyncStatus"", ""RowsSynced"", ""CreatedAt"", ""UpdatedAt"" FROM public.fn_get_connector_data_sources()",
            "dbo.sp_get_connector_data_sources");

        var list = new List<ConnectorDataSourceDefinition>();
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            while (await r.ReadAsync(ct))
            {
                list.Add(MapConnectorDataSource(r));
            }
        }

        foreach (var ds in list)
        {
            ds.Mappings = (await GetConnectorTableMappingsAsync(ds.Id, ct)).ToList();
            ds.RecentLogs = (await GetConnectorSyncLogsAsync(ds.Id, ct)).ToList();
        }
        return list;
    }

    public async Task<ConnectorDataSourceDefinition?> UpsertConnectorDataSourceAsync(ConnectorDataSourceDefinition ds, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(
            conn,
            @"SELECT ""Id"", ""Name"", ""Mode"", ""ModuleKey"", ""Status"", ""SourceEngine"", ""SourceHost"", ""SourcePort"", ""SourceDatabase"", ""SourceUsername"", ""HasSourcePassword"", ""SslMode"", ""AllowedAgentsJson"", ""TargetDestination"", ""TargetEngine"", ""TargetHost"", ""TargetPort"", ""TargetDatabase"", ""TargetUsername"", ""HasTargetPassword"", ""SyncMode"", ""Schedule"", ""LastSyncStatus"", ""RowsSynced"", ""CreatedAt"", ""UpdatedAt"" FROM public.fn_upsert_connector_data_source(@p_id, @p_name, @p_mode, @p_module_key, @p_status, @p_source_engine, @p_source_host, @p_source_port, @p_source_database, @p_source_username, @p_source_password_ciphertext, @p_ssl_mode, @p_allowed_agents_json, @p_target_destination, @p_target_engine, @p_target_host, @p_target_port, @p_target_database, @p_target_username, @p_target_password_ciphertext, @p_sync_mode, @p_schedule)",
            "dbo.sp_upsert_connector_data_source");
        var prefix = _useSqlServer ? "@" : "";
        AddParam(cmd, prefix + "p_id", ds.Id);
        AddParam(cmd, prefix + "p_name", ds.Name);
        AddParam(cmd, prefix + "p_mode", ds.Mode);
        AddParam(cmd, prefix + "p_module_key", ds.ModuleKey);
        AddParam(cmd, prefix + "p_status", ds.Status);
        AddParam(cmd, prefix + "p_source_engine", ds.SourceEngine);
        AddParam(cmd, prefix + "p_source_host", ds.SourceHost);
        AddParam(cmd, prefix + "p_source_port", ds.SourcePort);
        AddParam(cmd, prefix + "p_source_database", ds.SourceDatabase);
        AddParam(cmd, prefix + "p_source_username", ds.SourceUsername);
        AddParam(cmd, prefix + "p_source_password_ciphertext", ds.SourcePasswordCiphertext);
        AddParam(cmd, prefix + "p_ssl_mode", ds.SslMode);
        AddParam(cmd, prefix + "p_allowed_agents_json", ds.AllowedAgentsJson);
        AddParam(cmd, prefix + "p_target_destination", ds.TargetDestination);
        AddParam(cmd, prefix + "p_target_engine", ds.TargetEngine);
        AddParam(cmd, prefix + "p_target_host", ds.TargetHost);
        AddParam(cmd, prefix + "p_target_port", ds.TargetPort);
        AddParam(cmd, prefix + "p_target_database", ds.TargetDatabase);
        AddParam(cmd, prefix + "p_target_username", ds.TargetUsername);
        AddParam(cmd, prefix + "p_target_password_ciphertext", ds.TargetPasswordCiphertext);
        AddParam(cmd, prefix + "p_sync_mode", ds.SyncMode);
        AddParam(cmd, prefix + "p_schedule", ds.Schedule);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return MapConnectorDataSource(r);
    }

    public async Task<IReadOnlyList<ConnectorTableMapping>> GetConnectorTableMappingsAsync(int dataSourceId, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(
            conn,
            @"SELECT ""Id"", ""DataSourceId"", ""SourceTable"", ""WatermarkColumn"", ""TargetTable"", ""Enabled"" FROM public.fn_get_connector_table_mappings(@p_data_source_id)",
            "dbo.sp_get_connector_table_mappings");
        AddParam(cmd, _useSqlServer ? "@p_data_source_id" : "p_data_source_id", dataSourceId);

        var list = new List<ConnectorTableMapping>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new ConnectorTableMapping
            {
                Id = r.GetInt32(0),
                DataSourceId = r.GetInt32(1),
                SourceTable = r.IsDBNull(2) ? string.Empty : r.GetString(2),
                WatermarkColumn = r.IsDBNull(3) ? "id" : r.GetString(3),
                TargetTable = r.IsDBNull(4) ? string.Empty : r.GetString(4),
                Enabled = !r.IsDBNull(5) && r.GetBoolean(5)
            });
        }
        return list;
    }

    public async Task SetConnectorTableMappingsAsync(int dataSourceId, IEnumerable<ConnectorTableMapping> mappings, CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(mappings.Select(m => new
        {
            m.SourceTable,
            m.WatermarkColumn,
            m.TargetTable,
            m.Enabled
        }));
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(
            conn,
            "CALL public.sp_set_connector_table_mappings(@p_data_source_id, @p_mappings_json)",
            "dbo.sp_set_connector_table_mappings");
        var prefix = _useSqlServer ? "@" : "";
        AddParam(cmd, prefix + "p_data_source_id", dataSourceId);
        AddParam(cmd, prefix + "p_mappings_json", json);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<bool> UpdateConnectorDataSourceSyncStatusAsync(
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
        await using var conn = await OpenAsync(ct);
        if (_useSqlServer)
        {
            await using var cmd = CreateCommand(conn, string.Empty, "dbo.sp_update_connector_ds_sync_status");
            AddParam(cmd, "@p_id", id);
            AddParam(cmd, "@p_status", status);
            AddParam(cmd, "@p_last_sync_status", lastSyncStatus);
            AddParam(cmd, "@p_rows_synced", rowsSynced);
            AddParam(cmd, "@p_started_at", startedAt);
            AddParam(cmd, "@p_completed_at", completedAt);
            AddParam(cmd, "@p_log_status", logStatus);
            AddParam(cmd, "@p_log_message", logMessage);
            var affected = await cmd.ExecuteScalarAsync(ct);
            return affected is not null && affected != DBNull.Value && Convert.ToInt32(affected) > 0;
        }

        await using (var checkCmd = CreateCommand(
            conn,
            @"SELECT EXISTS (SELECT 1 FROM public.fn_get_connector_data_sources() WHERE ""Id"" = @p_id)",
            string.Empty))
        {
            AddParam(checkCmd, "p_id", id);
            var existsObj = await checkCmd.ExecuteScalarAsync(ct);
            if (existsObj is not bool exists || !exists) return false;
        }

        await using var callCmd = CreateCommand(
            conn,
            "CALL public.sp_update_connector_ds_sync_status(@p_id, @p_status, @p_last_sync_status, @p_rows_synced, @p_started_at, @p_completed_at, @p_log_status, @p_log_message)",
            string.Empty);
        AddParam(callCmd, "p_id", id);
        AddParam(callCmd, "p_status", status);
        AddParam(callCmd, "p_last_sync_status", lastSyncStatus);
        AddParam(callCmd, "p_rows_synced", rowsSynced);
        AddParam(callCmd, "p_started_at", startedAt);
        AddParam(callCmd, "p_completed_at", completedAt);
        AddParam(callCmd, "p_log_status", logStatus);
        AddParam(callCmd, "p_log_message", logMessage);
        await callCmd.ExecuteNonQueryAsync(ct);
        return true;
    }

    public async Task<IReadOnlyList<ConnectorSyncLog>> GetConnectorSyncLogsAsync(int dataSourceId, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(
            conn,
            @"SELECT ""Id"", ""DataSourceId"", ""StartedAt"", ""CompletedAt"", ""RowsSynced"", ""Status"", ""Message"" FROM public.fn_get_connector_sync_logs(@p_data_source_id)",
            "dbo.sp_get_connector_sync_logs");
        AddParam(cmd, _useSqlServer ? "@p_data_source_id" : "p_data_source_id", dataSourceId);

        var list = new List<ConnectorSyncLog>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new ConnectorSyncLog
            {
                Id = r.GetInt32(0),
                DataSourceId = r.GetInt32(1),
                StartedAt = r.IsDBNull(2) ? string.Empty : r.GetString(2),
                CompletedAt = r.IsDBNull(3) ? string.Empty : r.GetString(3),
                RowsSynced = r.IsDBNull(4) ? 0 : r.GetInt64(4),
                Status = r.IsDBNull(5) ? "Success" : r.GetString(5),
                Message = r.IsDBNull(6) ? string.Empty : r.GetString(6)
            });
        }
        return list;
    }

    public async Task<(string? SourcePasswordCiphertext, string? TargetPasswordCiphertext)?> GetConnectorDataSourceSecretsAsync(int id, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(
            conn,
            @"SELECT ""SourcePasswordCiphertext"", ""TargetPasswordCiphertext"" FROM public.fn_get_connector_ds_secrets(@p_id)",
            "dbo.sp_get_connector_ds_secrets");
        AddParam(cmd, _useSqlServer ? "@p_id" : "p_id", id);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return (
            r.IsDBNull(0) ? null : r.GetString(0),
            r.IsDBNull(1) ? null : r.GetString(1)
        );
    }

    public async Task<bool> DeleteConnectorDataSourceAsync(int id, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        if (_useSqlServer)
        {
            await using var cmd = CreateCommand(conn, string.Empty, "dbo.sp_delete_connector_data_source");
            AddParam(cmd, "@p_id", id);
            var affected = await cmd.ExecuteScalarAsync(ct);
            return affected is not null && affected != DBNull.Value && Convert.ToInt32(affected) > 0;
        }

        await using (var checkCmd = CreateCommand(
            conn,
            @"SELECT EXISTS (SELECT 1 FROM public.fn_get_connector_data_sources() WHERE ""Id"" = @p_id)",
            string.Empty))
        {
            AddParam(checkCmd, "p_id", id);
            var existsObj = await checkCmd.ExecuteScalarAsync(ct);
            if (existsObj is not bool exists || !exists) return false;
        }

        await using var callCmd = CreateCommand(conn, "CALL public.sp_delete_connector_data_source(@p_id)", string.Empty);
        AddParam(callCmd, "p_id", id);
        await callCmd.ExecuteNonQueryAsync(ct);
        return true;
    }

    public async Task<AccessKeySecretRecord?> GetAccessKeySecretRecordAsync(int keyId, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(
            conn,
            @"SELECT ""Id"", ""AgentId"", ""SecretKey"", ""ExpiresAt"", ""Status"" FROM public.fn_get_access_key_secret(@p_id)",
            "dbo.sp_get_access_key_secret");
        AddParam(cmd, (_useSqlServer ? "@" : "") + "p_id", keyId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return new AccessKeySecretRecord(
            Id: r.GetInt32(0),
            AgentId: r.GetInt32(1),
            AgentName: string.Empty,
            SecretKey: r.IsDBNull(2) ? null : r.GetString(2),
            ExpiresAt: r.IsDBNull(3) ? string.Empty : r.GetString(3),
            Status: r.IsDBNull(4) ? "Active" : r.GetString(4));
    }

    public async Task<IReadOnlyList<AccessKeySecretRecord>> GetActiveAccessKeySecretsAsync(CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(
            conn,
            @"SELECT ""Id"", ""AgentId"", ""AgentName"", ""SecretKey"", ""ExpiresAt"", ""Status"" FROM public.fn_get_active_access_key_secrets()",
            "dbo.sp_get_active_access_key_secrets");

        var list = new List<AccessKeySecretRecord>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            list.Add(new AccessKeySecretRecord(
                Id: r.GetInt32(0),
                AgentId: r.GetInt32(1),
                AgentName: r.IsDBNull(2) ? string.Empty : r.GetString(2),
                SecretKey: r.IsDBNull(3) ? null : r.GetString(3),
                ExpiresAt: r.IsDBNull(4) ? string.Empty : r.GetString(4),
                Status: r.IsDBNull(5) ? "Active" : r.GetString(5)));
        }
        return list;
    }

    public async Task<McpToolDefinition?> UpsertSyncedMcpToolAsync(
        int serverId,
        string sourceName,
        string toolName,
        string description,
        string inputSchemaJson,
        string defaultModule,
        string allowedAgentsCsv,
        CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = CreateCommand(
            conn,
            @"SELECT ""Id"", ""ServerId"", ""ToolName"", ""SourceType"", ""SourceName"", ""ModuleKey"", ""RequiredCapability"", ""ApprovalPolicy"", ""InputSchemaJson"", ""Description"", ""IsSystemTool"", ""Enabled"", ""AssignedAgents"", ""CreatedAt"", ""UpdatedAt"" FROM public.fn_upsert_mcp_tool_from_sync(@p_server_id, @p_source_name, @p_tool_name, @p_description, @p_input_schema_json, @p_default_module, @p_allowed_agents_csv)",
            "dbo.sp_upsert_mcp_tool_from_sync");
        var prefix = _useSqlServer ? "@" : "";
        AddParam(cmd, prefix + "p_server_id", serverId);
        AddParam(cmd, prefix + "p_source_name", sourceName);
        AddParam(cmd, prefix + "p_tool_name", toolName);
        AddParam(cmd, prefix + "p_description", description);
        AddParam(cmd, prefix + "p_input_schema_json", inputSchemaJson);
        AddParam(cmd, prefix + "p_default_module", defaultModule);
        AddParam(cmd, prefix + "p_allowed_agents_csv", allowedAgentsCsv);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return MapMcpTool(r);
    }
}
