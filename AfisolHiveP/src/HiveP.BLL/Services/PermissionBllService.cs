using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using HiveP.Application.DTOs;
using HiveP.Application.Interfaces;
using HiveP.DAL.Repositories;
using HiveP.Domain.Entities;
using HiveP.Domain.Enums;

namespace HiveP.BLL.Services;

/// <summary>
/// Business Logic Layer (BLL) for Permission & Scope and Authentication.
/// Enforces validation rules, admin authorization, last-admin protection,
/// and delegates persistence strictly to PermissionDalRepository (PostgreSQL Stored Procedures).
/// </summary>
public sealed class PermissionBllService
{
    private readonly PermissionDalRepository? _dal;
    private readonly IChatStore _store;
    private readonly IAgentStore _agents;
    private readonly PasswordHasherService _hasher;
    private readonly ConcurrentDictionary<int, (bool IsAdmin, DateTimeOffset ExpiresAt)> _adminCache = new();
    private readonly ConcurrentDictionary<string, PermissionScopeDto> _inMemoryScopes = new();

    private static readonly JsonSerializerOptions StrictJsonOpts = new()
    {
        PropertyNameCaseInsensitive = false
    };

    private static readonly Dictionary<string, string> DeptToModuleMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["HR Department"] = "hr",
        ["Finance Department"] = "finance",
        ["IT Department"] = "it",
        ["Marketing Department"] = "marketing"
    };

    public PermissionBllService(
        IChatStore store,
        IAgentStore agents,
        PasswordHasherService hasher,
        PermissionDalRepository? dal = null)
    {
        _store = store;
        _agents = agents;
        _hasher = hasher;
        _dal = dal;
    }

    public async Task<bool> IsAdminAsync(int userId, CancellationToken ct = default)
    {
        if (userId <= 0) return false;
        var now = DateTimeOffset.UtcNow;
        if (_adminCache.TryGetValue(userId, out var cached) && cached.ExpiresAt > now)
            return cached.IsAdmin;

        bool isAdmin;
        if (_dal is not null)
        {
            var rec = await _dal.GetUserRoleByIdAsync(userId, ct);
            isAdmin = rec is not null && !rec.IsAgent && rec.Role == UserRole.Admin;
        }
        else
        {
            var u = await _store.GetUserAsync(userId, ct);
            isAdmin = u is not null && !u.IsAgent && u.Role == UserRole.Admin;
        }

        _adminCache[userId] = (isAdmin, now.AddSeconds(15));
        return isAdmin;
    }

    public void InvalidateAdminCache(int? userId = null)
    {
        if (userId.HasValue) _adminCache.TryRemove(userId.Value, out _);
        else _adminCache.Clear();
    }

    public async Task<IReadOnlyList<PermissionScopeDto>> GetScopesAsync(string targetType, CancellationToken ct = default)
    {
        var normalizedType = NormalizeTargetType(targetType);
        if (_dal is not null)
        {
            var rows = await _dal.GetPermissionScopesAsync(normalizedType, ct);
            return rows.Select(MapRow).ToList();
        }

        // InMemory fallback
        if (normalizedType == "Agent")
        {
            var agents = await _agents.GetAgentsAsync(ct);
            return agents.Select(a =>
            {
                var key = $"Agent:{a.Id}";
                if (_inMemoryScopes.TryGetValue(key, out var existing)) return existing;
                return new PermissionScopeDto(
                    a.Id, "Agent", a.Name, $"{a.AgentType} · {a.Provider}", a.IsEnabled, false,
                    "Default (Unconfigured)", Array.Empty<string>(), true,
                    "Security Scope Policy: This AI Agent has no configured permission scope (default-deny).",
                    ModuleCapabilitiesDto.DefaultDenyAgent(), DateTimeOffset.UtcNow);
            }).ToList();
        }

        var users = (await _store.SearchUsersAsync("", ct)).Where(u => !u.IsAgent);
        return users.Select(u =>
        {
            var key = $"User:{u.Id}";
            if (_inMemoryScopes.TryGetValue(key, out var existing)) return existing;
            var isAdmin = u.Role == UserRole.Admin;
            return new PermissionScopeDto(
                u.Id, "User", u.DisplayName, $"{u.Role} · {u.Email}", true, false,
                isAdmin ? "Full Admin" : "Default (Unconfigured)",
                isAdmin ? DeptToModuleMap.Keys.ToList() : Array.Empty<string>(),
                false,
                "Security Scope Policy: Your user account is not authorized for this department or capability.",
                isAdmin ? ModuleCapabilitiesDto.FullAdmin() : ModuleCapabilitiesDto.NonAdminBaseline(),
                DateTimeOffset.UtcNow);
        }).ToList();
    }

    public async Task<PermissionScopeDto> UpsertScopeAsync(
        string targetType,
        int targetId,
        int actorAdminUserId,
        UpsertPermissionScopeDto req,
        CancellationToken ct = default)
    {
        var normalizedType = NormalizeTargetType(targetType);
        if (targetId <= 0) throw new ArgumentException("Valid TargetId is required.");

        if (normalizedType == "User" && targetId == actorAdminUserId)
            throw new InvalidOperationException("Security Policy (N1): Admins cannot modify their own permission scope.");

        var validDepts = _dal is not null
            ? await _dal.GetValidDepartmentsAsync(ct)
            : DeptToModuleMap.Keys.ToList();

        var validSet = new HashSet<string>(validDepts, StringComparer.OrdinalIgnoreCase);
        var cleanDepts = new List<string>();
        foreach (var d in req.AllowedDepartments ?? new List<string>())
        {
            var matched = validDepts.FirstOrDefault(v => string.Equals(v, d?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (matched is null || !validSet.Contains(matched))
                throw new ArgumentException($"Invalid department name: '{d}'.");
            if (!cleanDepts.Contains(matched, StringComparer.OrdinalIgnoreCase))
                cleanDepts.Add(matched);
        }

        if (req.StrictScopeEnforcement && cleanDepts.Count == 0)
            throw new ArgumentException("Strict scope enforcement requires at least 1 allowed department.");

        // Deep-clone & validate capabilities DTO (N6)
        var caps = CloneAndEnforceStrictCaps(req.ModuleCapabilities ?? new ModuleCapabilitiesDto(), cleanDepts, req.StrictScopeEnforcement);

        // Sanitize blocked response template (N10)
        var cleanBlocked = SanitizePlainText(req.BlockedResponseTemplate, 500);
        if (string.IsNullOrWhiteSpace(cleanBlocked))
            cleanBlocked = "Security Scope Policy: Action blocked by Permission & Scope policy.";

        var cleanPreset = SanitizePlainText(req.PresetName, 64);
        if (string.IsNullOrWhiteSpace(cleanPreset))
            cleanPreset = "Custom";

        // Last-admin protection (N1)
        if (normalizedType == "User" && _dal is not null)
        {
            var targetRole = await _dal.GetUserRoleByIdAsync(targetId, ct);
            if (targetRole is not null && targetRole.Role == UserRole.Admin)
            {
                var remainsFullAdmin = req.IsActive && !req.StrictScopeEnforcement && string.Equals(cleanPreset, "Full Admin", StringComparison.OrdinalIgnoreCase);
                if (!remainsFullAdmin)
                {
                    var otherAdmins = await _dal.CountActiveAdminsAsync(targetId, ct);
                    if (otherAdmins <= 0)
                        throw new InvalidOperationException("Security Policy: Cannot restrict or deactivate the last active Admin user.");
                }
            }
        }

        var deptsJson = JsonSerializer.Serialize(cleanDepts);
        var capsJson = JsonSerializer.Serialize(caps, StrictJsonOpts);

        if (_dal is not null)
        {
            await _dal.UpsertPermissionScopeAsync(
                normalizedType, targetId, cleanPreset, deptsJson,
                req.StrictScopeEnforcement, cleanBlocked, capsJson, req.IsActive, ct);
            InvalidateAdminCache(normalizedType == "User" ? targetId : null);

            var all = await GetScopesAsync(normalizedType, ct);
            var saved = all.FirstOrDefault(x => x.TargetId == targetId);
            if (saved is not null) return saved;
        }

        var dto = new PermissionScopeDto(
            targetId, normalizedType, $"{normalizedType} #{targetId}", "", req.IsActive, true,
            cleanPreset, cleanDepts, req.StrictScopeEnforcement, cleanBlocked, caps, DateTimeOffset.UtcNow);
        _inMemoryScopes[$"{normalizedType}:{targetId}"] = dto;
        return dto;
    }

    public async Task<ScopeKpiDto> GetKpisAsync(int hours = 24, CancellationToken ct = default)
    {
        if (_dal is not null)
            return await _dal.GetScopeKpisAsync(hours, ct);

        var agents = _inMemoryScopes.Values.Count(x => x.TargetType == "Agent" && x.IsActive);
        return new ScopeKpiDto(agents, agents, 0, 0, agents, 0);
    }

    public async Task<IReadOnlyList<ScopeAuditLogDto>> GetAuditLogsAsync(int limit = 50, CancellationToken ct = default)
    {
        if (_dal is not null)
            return await _dal.GetScopeAuditLogsAsync(limit, ct);

        return Array.Empty<ScopeAuditLogDto>();
    }

    public async Task<ScopeTestResponseDto> SimulateScopeAsync(ScopeTestRequestDto req, CancellationToken ct = default)
    {
        var (detectedDept, detectedMod, detectedCap) = ScopeEnforcer.ClassifyRequest(req.Prompt);
        var dept = string.IsNullOrWhiteSpace(req.RequiredDepartment) ? detectedDept : req.RequiredDepartment.Trim();
        var mod = string.IsNullOrWhiteSpace(req.Module) ? detectedMod : req.Module.Trim();
        var cap = string.IsNullOrWhiteSpace(req.Capability) ? detectedCap : req.Capability.Trim();

        if (_dal is null)
        {
            return new ScopeTestResponseDto(
                true, "", "InMemory mode: user allowed.", "InMemory mode: agent allowed.",
                "InMemory baseline check", dept ?? "General", mod, cap);
        }

        var userRes = await _dal.CheckAndLogScopeAsync("User", req.UserId, req.UserId, dept, mod, cap, req.Prompt, dryRun: true, ct);
        var agentRes = await _dal.CheckAndLogScopeAsync("Agent", req.AgentId, req.UserId, dept, mod, cap, req.Prompt, dryRun: true, ct);

        var allowed = userRes.IsAllowed && agentRes.IsAllowed;
        var blockedMsg = !agentRes.IsAllowed ? agentRes.BlockedResponse : userRes.BlockedResponse;
        var effectiveReason = !agentRes.IsAllowed
            ? agentRes.Reason
            : (!userRes.IsAllowed ? userRes.Reason : "Both User and Agent scopes permit this operation.");

        return new ScopeTestResponseDto(
            IsAllowed: allowed,
            BlockedResponse: allowed ? "" : blockedMsg,
            UserTrace: $"{(userRes.IsAllowed ? "ALLOW" : "DENY")}: {userRes.Reason}",
            AgentTrace: $"{(agentRes.IsAllowed ? "ALLOW" : "DENY")}: {agentRes.Reason}",
            EffectiveReason: effectiveReason,
            DetectedDepartment: dept ?? "General",
            DetectedModule: mod,
            DetectedCapability: cap);
    }

    public async Task<User?> AuthenticateUserAsync(string emailOrUsername, string password, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(emailOrUsername) || string.IsNullOrWhiteSpace(password))
            return null;

        if (_dal is not null)
        {
            var auth = await _dal.GetUserAuthByEmailAsync(emailOrUsername.Trim(), ct);
            if (auth is null)
            {
                // Constant-work dummy verification so unknown accounts take the
                // same time as a wrong password (prevents user enumeration).
                DummyVerify(password);
                return null;
            }
            if (!_hasher.VerifyPassword(password, auth.PasswordHash))
                return null;

            return new User
            {
                Id = auth.UserId,
                Username = auth.Username,
                DisplayName = auth.DisplayName,
                Email = auth.Email,
                Role = auth.Role,
                IsAgent = false
            };
        }

        var u = await _store.GetUserByEmailAsync(emailOrUsername.Trim(), ct);
        if (u is null || u.IsAgent)
        {
            DummyVerify(password);
            return null;
        }
        return _hasher.VerifyPassword(password, u.PasswordHash) ? u : null;
    }

    private static readonly byte[] DummySalt = new byte[]
    {
        0x48, 0x69, 0x76, 0x65, 0x50, 0x2d, 0x64, 0x75, 0x6d, 0x6d, 0x79, 0x2d, 0x73, 0x61, 0x6c, 0x74
    };

    private static void DummyVerify(string password)
    {
        _ = Rfc2898DeriveBytes.Pbkdf2(password, DummySalt, 600_000, HashAlgorithmName.SHA256, 32);
    }

    public async Task EnsureDefaultPasswordsAsync(string seedPassword, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(seedPassword)) return;
        var hash = _hasher.HashPassword(seedPassword);
        if (_dal is not null)
        {
            var missingIds = await _dal.GetUsersWithoutPasswordHashAsync(ct);
            foreach (var uid in missingIds)
            {
                // Never hand a shared seed password to an Admin account; admins
                // must set their own password. Unknown users are skipped too.
                var existing = await _store.GetUserAsync(uid, ct);
                if (existing is null || existing.Role == UserRole.Admin || existing.IsAgent) continue;
                await _dal.SetUserPasswordHashAsync(uid, hash, ct);
            }
        }
        else
        {
            var users = await _store.SearchUsersAsync("", ct);
            foreach (var u in users.Where(x => !x.IsAgent && x.Role != UserRole.Admin && string.IsNullOrWhiteSpace(x.PasswordHash)))
            {
                u.PasswordHash = hash;
            }
        }
    }

    public async Task<User?> RegisterDeveloperAsync(string username, string displayName, string email, string password, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password) || password.Length < 8)
            throw new ArgumentException("Email and a password of at least 8 characters are required.");

        var hash = _hasher.HashPassword(password);
        if (_dal is null) return null;

        var newId = await _dal.RegisterUserAsync(username.Trim(), displayName.Trim(), email.Trim(), hash, ct);
        if (newId <= 0) return null;

        return new User
        {
            Id = newId,
            Username = username.Trim(),
            DisplayName = displayName.Trim(),
            Email = email.Trim(),
            Role = UserRole.Developer,
            Status = PresenceStatus.Online,
            IsAgent = false
        };
    }

    private static string NormalizeTargetType(string targetType)
    {
        if (string.Equals(targetType, "Agent", StringComparison.OrdinalIgnoreCase)) return "Agent";
        if (string.Equals(targetType, "User", StringComparison.OrdinalIgnoreCase)) return "User";
        throw new ArgumentException("TargetType must be 'Agent' or 'User'.");
    }

    private static ModuleCapabilitiesDto CloneAndEnforceStrictCaps(ModuleCapabilitiesDto input, List<string> allowedDepts, bool strict)
    {
        var dto = new ModuleCapabilitiesDto
        {
            Hr = input.Hr.Clone(),
            Finance = input.Finance.Clone(),
            It = input.It.Clone(),
            Marketing = input.Marketing.Clone(),
            Tasks = input.Tasks.Clone(),
            ChatFiles = input.ChatFiles.Clone()
        };

        if (!strict) return dto;

        var deptSet = new HashSet<string>(allowedDepts, StringComparer.OrdinalIgnoreCase);
        if (!deptSet.Contains("HR Department")) dto.Hr = CapabilitySetDto.AllOff();
        if (!deptSet.Contains("Finance Department")) dto.Finance = CapabilitySetDto.AllOff();
        if (!deptSet.Contains("IT Department")) dto.It = CapabilitySetDto.AllOff();
        if (!deptSet.Contains("Marketing Department")) dto.Marketing = CapabilitySetDto.AllOff();

        dto.Hr.CrossDepartment = false;
        dto.Finance.CrossDepartment = false;
        dto.It.CrossDepartment = false;
        dto.Marketing.CrossDepartment = false;
        dto.Tasks.CrossDepartment = false;
        dto.ChatFiles.CrossDepartment = false;

        return dto;
    }

    private static string SanitizePlainText(string? raw, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var clean = raw.Replace("<", "").Replace(">", "").Trim();
        return clean.Length > maxLen ? clean[..maxLen] : clean;
    }

    private static PermissionScopeDto MapRow(RawPermissionScopeRow r)
    {
        List<string> depts;
        try
        {
            depts = JsonSerializer.Deserialize<List<string>>(r.AllowedDepartmentsJson) ?? new List<string>();
        }
        catch
        {
            depts = new List<string>();
        }

        ModuleCapabilitiesDto caps;
        try
        {
            caps = JsonSerializer.Deserialize<ModuleCapabilitiesDto>(r.ModuleCapabilitiesJson, StrictJsonOpts)
                ?? ModuleCapabilitiesDto.DefaultDenyAgent();
        }
        catch
        {
            caps = r.TargetType == "Agent" ? ModuleCapabilitiesDto.DefaultDenyAgent() : ModuleCapabilitiesDto.NonAdminBaseline();
        }

        return new PermissionScopeDto(
            r.TargetId, r.TargetType, r.DisplayName, r.Subtitle, r.IsActive, r.IsConfigured,
            r.PresetName, depts, r.StrictEnforcement, r.BlockedTemplate, caps, r.UpdatedAt);
    }
}
