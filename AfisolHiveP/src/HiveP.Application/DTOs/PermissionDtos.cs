using System.Text.Json.Serialization;
using HiveP.Domain.Enums;

namespace HiveP.Application.DTOs;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CapabilitySetDto
{
    [JsonPropertyName("read")]
    public bool Read { get; set; }

    [JsonPropertyName("create")]
    public bool Create { get; set; }

    [JsonPropertyName("update")]
    public bool Update { get; set; }

    [JsonPropertyName("executeTools")]
    public bool ExecuteTools { get; set; }

    [JsonPropertyName("accessFiles")]
    public bool AccessFiles { get; set; }

    [JsonPropertyName("crossDepartment")]
    public bool CrossDepartment { get; set; }

    public CapabilitySetDto Clone() => new()
    {
        Read = Read,
        Create = Create,
        Update = Update,
        ExecuteTools = ExecuteTools,
        AccessFiles = AccessFiles,
        CrossDepartment = CrossDepartment
    };

    public static CapabilitySetDto AllOff() => new();

    public static CapabilitySetDto AllOn(bool crossDepartment = true) => new()
    {
        Read = true,
        Create = true,
        Update = true,
        ExecuteTools = true,
        AccessFiles = true,
        CrossDepartment = crossDepartment
    };

    public bool GetFlag(string capability) => capability switch
    {
        "read" => Read,
        "create" => Create,
        "update" => Update,
        "executeTools" => ExecuteTools,
        "accessFiles" => AccessFiles,
        "crossDepartment" => CrossDepartment,
        _ => false
    };
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ModuleCapabilitiesDto
{
    [JsonPropertyName("hr")]
    public CapabilitySetDto Hr { get; set; } = new();

    [JsonPropertyName("finance")]
    public CapabilitySetDto Finance { get; set; } = new();

    [JsonPropertyName("it")]
    public CapabilitySetDto It { get; set; } = new();

    [JsonPropertyName("marketing")]
    public CapabilitySetDto Marketing { get; set; } = new();

    [JsonPropertyName("tasks")]
    public CapabilitySetDto Tasks { get; set; } = new();

    [JsonPropertyName("chat_files")]
    public CapabilitySetDto ChatFiles { get; set; } = new();

    public CapabilitySetDto GetModule(string module) => module switch
    {
        "hr" => Hr,
        "finance" => Finance,
        "it" => It,
        "marketing" => Marketing,
        "tasks" => Tasks,
        "chat_files" => ChatFiles,
        _ => CapabilitySetDto.AllOff()
    };

    public static ModuleCapabilitiesDto DefaultDenyAgent() => new()
    {
        Hr = CapabilitySetDto.AllOff(),
        Finance = CapabilitySetDto.AllOff(),
        It = CapabilitySetDto.AllOff(),
        Marketing = CapabilitySetDto.AllOff(),
        Tasks = CapabilitySetDto.AllOff(),
        ChatFiles = new CapabilitySetDto { Read = true }
    };

    public static ModuleCapabilitiesDto FullAdmin() => new()
    {
        Hr = CapabilitySetDto.AllOn(true),
        Finance = CapabilitySetDto.AllOn(true),
        It = CapabilitySetDto.AllOn(true),
        Marketing = CapabilitySetDto.AllOn(true),
        Tasks = CapabilitySetDto.AllOn(true),
        ChatFiles = CapabilitySetDto.AllOn(true)
    };

    public static ModuleCapabilitiesDto NonAdminBaseline() => new()
    {
        Hr = new CapabilitySetDto { Read = true, Create = true },
        Finance = new CapabilitySetDto { Read = true, Create = true },
        It = new CapabilitySetDto { Read = true, Create = true },
        Marketing = new CapabilitySetDto { Read = true, Create = true },
        Tasks = new CapabilitySetDto { Read = true, Create = true },
        ChatFiles = new CapabilitySetDto { Read = true, Create = true, AccessFiles = true }
    };
}

public sealed record PermissionScopeDto(
    int TargetId,
    string TargetType,
    string DisplayName,
    string Subtitle,
    bool IsActive,
    bool IsConfigured,
    string PresetName,
    IReadOnlyList<string> AllowedDepartments,
    bool StrictScopeEnforcement,
    string BlockedResponseTemplate,
    ModuleCapabilitiesDto ModuleCapabilities,
    DateTimeOffset UpdatedAt);

public sealed record UpsertPermissionScopeDto(
    string PresetName,
    List<string> AllowedDepartments,
    bool StrictScopeEnforcement,
    string BlockedResponseTemplate,
    ModuleCapabilitiesDto ModuleCapabilities,
    bool IsActive = true);

public sealed record ScopeTestRequestDto(
    int UserId,
    int AgentId,
    string Prompt,
    string? RequiredDepartment = null,
    string? Module = null,
    string? Capability = null);

public sealed record ScopeTestResponseDto(
    bool IsAllowed,
    string BlockedResponse,
    string UserTrace,
    string AgentTrace,
    string EffectiveReason,
    string DetectedDepartment,
    string DetectedModule,
    string DetectedCapability);

public sealed record ScopeKpiDto(
    int ScopedAgents,
    int StrictAgents,
    int FlexibleAgents,
    int ScopedUsers,
    int StrictEntities,
    int BlockedRecent);

public sealed record ScopeAuditLogDto(
    int Id,
    string TargetType,
    int TargetId,
    string TargetName,
    int? ActorUserId,
    string ActorName,
    string AttemptedAction,
    string? RequiredDepartment,
    string Outcome,
    string Reason,
    DateTimeOffset CreatedAt);

public sealed record ScopeEvaluationResult(
    bool IsAllowed,
    string BlockedResponse,
    string Reason);

public sealed record RawPermissionScopeRow(
    int TargetId,
    string TargetType,
    string DisplayName,
    string Subtitle,
    bool IsActive,
    bool IsConfigured,
    string PresetName,
    string AllowedDepartmentsJson,
    bool StrictEnforcement,
    string BlockedTemplate,
    string ModuleCapabilitiesJson,
    DateTimeOffset UpdatedAt);

public sealed record UserAuthRecord(
    int UserId,
    string Username,
    string DisplayName,
    string Email,
    UserRole Role,
    string? PasswordHash);

public sealed record UserRoleRecord(
    int UserId,
    UserRole Role,
    bool IsAgent,
    string DisplayName);
