using HiveP.Application.DTOs;
using HiveP.Domain.Enums;
using Npgsql;

namespace HiveP.DAL.Repositories;

/// <summary>
/// Data Access Layer (DAL) for Permission & Scope and DB-backed Authentication.
/// Strictly follows AGENT.md: executes ONLY PostgreSQL Stored Procedures (CALL public.sp_*)
/// and Functions (SELECT ... FROM public.fn_*) with parameterized NpgsqlCommand.
/// </summary>
public sealed class PermissionDalRepository
{
    private readonly string _connectionString;

    public PermissionDalRepository(string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new ArgumentException("Database connection string is required.", nameof(connectionString));
        _connectionString = connectionString;
    }

    private async Task<NpgsqlConnection> OpenAsync(CancellationToken ct)
    {
        var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        return conn;
    }

    public async Task<IReadOnlyList<RawPermissionScopeRow>> GetPermissionScopesAsync(string targetType, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT target_id, target_type, display_name, subtitle, is_active, is_configured, preset_name, allowed_departments, strict_enforcement, blocked_template, module_capabilities_json, updated_at FROM public.fn_get_permission_scopes(@p_target_type)",
            conn);
        cmd.Parameters.AddWithValue("p_target_type", targetType);

        var rows = new List<RawPermissionScopeRow>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            rows.Add(new RawPermissionScopeRow(
                TargetId: r.GetInt32(0),
                TargetType: r.GetString(1),
                DisplayName: r.GetString(2),
                Subtitle: r.IsDBNull(3) ? "" : r.GetString(3),
                IsActive: r.GetBoolean(4),
                IsConfigured: r.GetBoolean(5),
                PresetName: r.IsDBNull(6) ? "Custom" : r.GetString(6),
                AllowedDepartmentsJson: r.IsDBNull(7) ? "[]" : r.GetString(7),
                StrictEnforcement: r.GetBoolean(8),
                BlockedTemplate: r.IsDBNull(9) ? "Action blocked by Permission & Scope policy." : r.GetString(9),
                ModuleCapabilitiesJson: r.IsDBNull(10) ? "{}" : r.GetString(10),
                UpdatedAt: r.IsDBNull(11) ? DateTimeOffset.UtcNow : r.GetFieldValue<DateTimeOffset>(11)));
        }
        return rows;
    }

    public async Task UpsertPermissionScopeAsync(
        string targetType,
        int targetId,
        string presetName,
        string allowedDepartmentsJson,
        bool strictEnforcement,
        string blockedTemplate,
        string moduleCapabilitiesJson,
        bool isActive,
        CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "CALL public.sp_upsert_permission_scope(@p_target_type, @p_target_id, @p_preset_name, @p_allowed_departments, @p_strict_enforcement, @p_blocked_template, @p_module_capabilities_json, @p_is_active)",
            conn);
        cmd.Parameters.AddWithValue("p_target_type", targetType);
        cmd.Parameters.AddWithValue("p_target_id", targetId);
        cmd.Parameters.AddWithValue("p_preset_name", presetName);
        cmd.Parameters.AddWithValue("p_allowed_departments", allowedDepartmentsJson);
        cmd.Parameters.AddWithValue("p_strict_enforcement", strictEnforcement);
        cmd.Parameters.AddWithValue("p_blocked_template", blockedTemplate);
        cmd.Parameters.AddWithValue("p_module_capabilities_json", moduleCapabilitiesJson);
        cmd.Parameters.AddWithValue("p_is_active", isActive);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<int?> ResolveAgentIdByNameAsync(string agentName, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT public.fn_resolve_agent_id_by_name(@p_name)",
            conn);
        cmd.Parameters.AddWithValue("p_name", agentName ?? string.Empty);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is int id ? id : null;
    }

    public async Task<ScopeEvaluationResult> CheckAndLogScopeAsync(
        string targetType,
        int targetId,
        int? actorUserId,
        string? requiredDepartment,
        string? module,
        string? capability,
        string attemptedAction,
        bool dryRun = false,
        CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT is_allowed, blocked_response, reason FROM public.fn_check_and_log_scope(@p_target_type, @p_target_id, @p_actor_user_id, @p_required_department, @p_module, @p_capability, @p_attempted_action, @p_dry_run)",
            conn);
        cmd.Parameters.AddWithValue("p_target_type", targetType);
        cmd.Parameters.AddWithValue("p_target_id", targetId);
        cmd.Parameters.AddWithValue("p_actor_user_id", (object?)actorUserId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("p_required_department", (object?)requiredDepartment ?? DBNull.Value);
        cmd.Parameters.AddWithValue("p_module", (object?)module ?? DBNull.Value);
        cmd.Parameters.AddWithValue("p_capability", (object?)capability ?? DBNull.Value);
        cmd.Parameters.AddWithValue("p_attempted_action", attemptedAction ?? string.Empty);
        cmd.Parameters.AddWithValue("p_dry_run", dryRun);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
        {
            return new ScopeEvaluationResult(false, "Action blocked by Permission & Scope policy.", "No evaluation returned.");
        }

        return new ScopeEvaluationResult(
            IsAllowed: r.GetBoolean(0),
            BlockedResponse: r.IsDBNull(1) ? "" : r.GetString(1),
            Reason: r.IsDBNull(2) ? "" : r.GetString(2));
    }

    public async Task<ScopeKpiDto> GetScopeKpisAsync(int hours = 24, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT scoped_agents, strict_agents, flexible_agents, scoped_users, strict_entities, blocked_recent FROM public.fn_get_scope_kpis(@p_hours)",
            conn);
        cmd.Parameters.AddWithValue("p_hours", hours);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
        {
            return new ScopeKpiDto(0, 0, 0, 0, 0, 0);
        }

        return new ScopeKpiDto(
            ScopedAgents: r.GetInt32(0),
            StrictAgents: r.GetInt32(1),
            FlexibleAgents: r.GetInt32(2),
            ScopedUsers: r.GetInt32(3),
            StrictEntities: r.GetInt32(4),
            BlockedRecent: r.GetInt32(5));
    }

    public async Task<IReadOnlyList<ScopeAuditLogDto>> GetScopeAuditLogsAsync(int limit = 50, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT id, target_type, target_id, target_name, actor_user_id, actor_name, attempted_action, required_department, outcome, reason, created_at FROM public.fn_get_scope_audit_logs(@p_limit)",
            conn);
        cmd.Parameters.AddWithValue("p_limit", limit);

        var logs = new List<ScopeAuditLogDto>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            logs.Add(new ScopeAuditLogDto(
                Id: r.GetInt32(0),
                TargetType: r.GetString(1),
                TargetId: r.GetInt32(2),
                TargetName: r.IsDBNull(3) ? "" : r.GetString(3),
                ActorUserId: r.IsDBNull(4) ? null : r.GetInt32(4),
                ActorName: r.IsDBNull(5) ? "System" : r.GetString(5),
                AttemptedAction: r.IsDBNull(6) ? "" : r.GetString(6),
                RequiredDepartment: r.IsDBNull(7) ? null : r.GetString(7),
                Outcome: r.GetString(8),
                Reason: r.IsDBNull(9) ? "" : r.GetString(9),
                CreatedAt: r.GetFieldValue<DateTimeOffset>(10)));
        }
        return logs;
    }

    public async Task<IReadOnlyList<string>> GetValidDepartmentsAsync(CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT dept_name FROM public.fn_get_valid_departments()",
            conn);

        var list = new List<string>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            if (!r.IsDBNull(0)) list.Add(r.GetString(0));
        }
        return list;
    }

    public async Task<int> CountActiveAdminsAsync(int? excludeUserId = null, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT public.fn_count_active_admins(@p_exclude_user_id)",
            conn);
        cmd.Parameters.AddWithValue("p_exclude_user_id", (object?)excludeUserId ?? DBNull.Value);
        var val = await cmd.ExecuteScalarAsync(ct);
        return val is int cnt ? cnt : 0;
    }

    public async Task<UserAuthRecord?> GetUserAuthByEmailAsync(string emailOrUsername, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT user_id, username, display_name, email, role_int, password_hash FROM public.fn_get_user_auth_by_email(@p_email)",
            conn);
        cmd.Parameters.AddWithValue("p_email", emailOrUsername ?? string.Empty);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;

        var roleInt = r.GetInt32(4);
        var role = Enum.IsDefined(typeof(UserRole), roleInt) ? (UserRole)roleInt : UserRole.Developer;
        return new UserAuthRecord(
            UserId: r.GetInt32(0),
            Username: r.IsDBNull(1) ? "" : r.GetString(1),
            DisplayName: r.GetString(2),
            Email: r.GetString(3),
            Role: role,
            PasswordHash: r.IsDBNull(5) ? null : r.GetString(5));
    }

    public async Task<UserRoleRecord?> GetUserRoleByIdAsync(int userId, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT user_id, role_int, is_agent, display_name FROM public.fn_get_user_role_by_id(@p_user_id)",
            conn);
        cmd.Parameters.AddWithValue("p_user_id", userId);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;

        var roleInt = r.GetInt32(1);
        var role = Enum.IsDefined(typeof(UserRole), roleInt) ? (UserRole)roleInt : UserRole.Developer;
        return new UserRoleRecord(
            UserId: r.GetInt32(0),
            Role: role,
            IsAgent: r.GetBoolean(2),
            DisplayName: r.GetString(3));
    }

    public async Task SetUserPasswordHashAsync(int userId, string passwordHash, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "CALL public.sp_set_user_password_hash(@p_user_id, @p_password_hash)",
            conn);
        cmd.Parameters.AddWithValue("p_user_id", userId);
        cmd.Parameters.AddWithValue("p_password_hash", passwordHash);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<int> RegisterUserAsync(
        string username,
        string displayName,
        string email,
        string passwordHash,
        CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT public.fn_register_user(@p_username, @p_display_name, @p_email, @p_password_hash)",
            conn);
        cmd.Parameters.AddWithValue("p_username", username);
        cmd.Parameters.AddWithValue("p_display_name", displayName);
        cmd.Parameters.AddWithValue("p_email", email);
        cmd.Parameters.AddWithValue("p_password_hash", passwordHash);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is int id ? id : -1;
    }

    public async Task<IReadOnlyList<int>> GetUsersWithoutPasswordHashAsync(CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT user_id FROM public.fn_get_users_without_password_hash()",
            conn);

        var ids = new List<int>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            ids.Add(r.GetInt32(0));
        }
        return ids;
    }
}
