using HiveP.Application.Interfaces;
using HiveP.BLL.Services;
using HiveP.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HiveP.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v2/connectors")]
public sealed class ConnectorsController : ControllerBase
{
    private readonly ConnectorBllService _bll;
    private readonly IScopeEnforcer _scopeEnforcer;
    private readonly IJwtTokenService _jwt;

    public ConnectorsController(ConnectorBllService bll, IScopeEnforcer scopeEnforcer, IJwtTokenService jwt)
    {
        _bll = bll;
        _scopeEnforcer = scopeEnforcer;
        _jwt = jwt;
    }

    private int? CurrentUserId()
    {
        var auth = Request.Headers.Authorization.ToString();
        var token = auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? auth["Bearer ".Length..].Trim() : "";
        return string.IsNullOrWhiteSpace(token) ? null : _jwt.ValidateToken(token);
    }

    [HttpGet("apis")]
    public async Task<IActionResult> GetApis(CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to view API connectors." });
        return Ok(await _bll.GetApisAsync(ct));
    }

    [HttpPost("apis")]
    public async Task<IActionResult> CreateApi([FromBody] ConnectorApiDto req, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to create API connectors." });
        try
        {
            var saved = await _bll.SaveApiAsync(MapApiDto(0, req), req.Secret, ct);
            if (saved is null) return BadRequest(new { error = "Failed to save API connector." });
            return Created($"/api/v2/connectors/apis/{saved.Id}", saved);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPatch("apis/{id:int}")]
    public async Task<IActionResult> UpdateApi(int id, [FromBody] ConnectorApiDto req, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to update API connectors." });
        if (id <= 0)
            return BadRequest(new { error = "Connector API ID must be greater than zero." });
        try
        {
            var saved = await _bll.SaveApiAsync(MapApiDto(id, req), req.Secret, ct);
            return saved is null ? NotFound(new { error = "API connector not found." }) : Ok(saved);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("apis/{id:int}/test")]
    public async Task<IActionResult> TestApi(int id, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to test API connectors." });
        if (id <= 0)
            return BadRequest(new { error = "Connector API ID must be greater than zero." });
        try
        {
            var result = await _bll.TestApiConnectionAsync(id, ct);
            return result is null ? NotFound(new { error = "API connector not found." }) : Ok(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpDelete("apis/{id:int}")]
    public async Task<IActionResult> DeleteApi(int id, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to delete API connectors." });
        if (id <= 0)
            return BadRequest(new { error = "Connector API ID must be greater than zero." });
        try
        {
            var deleted = await _bll.DeleteApiAsync(id, ct);
            return deleted ? Ok(new { ok = true }) : NotFound(new { error = "API connector not found." });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpGet("data-sources")]
    public async Task<IActionResult> GetDataSources(CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to view data sources." });
        return Ok(await _bll.GetDataSourcesAsync(ct));
    }

    [HttpPost("data-sources")]
    public async Task<IActionResult> CreateDataSource([FromBody] ConnectorDataSourceDto req, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to create data sources." });
        try
        {
            var saved = await _bll.SaveDataSourceAsync(MapDataSourceDto(0, req), req.SourcePassword, req.TargetPassword, ct);
            if (saved is null) return BadRequest(new { error = "Failed to save data source." });
            return Created($"/api/v2/connectors/data-sources/{saved.Id}", saved);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPatch("data-sources/{id:int}")]
    public async Task<IActionResult> UpdateDataSource(int id, [FromBody] ConnectorDataSourceDto req, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to update data sources." });
        if (id <= 0)
            return BadRequest(new { error = "Data Source ID must be greater than zero." });
        try
        {
            var saved = await _bll.SaveDataSourceAsync(MapDataSourceDto(id, req), req.SourcePassword, req.TargetPassword, ct);
            return saved is null ? NotFound(new { error = "Data source not found." }) : Ok(saved);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("data-sources/{id:int}/test")]
    public async Task<IActionResult> TestDataSource(int id, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to test data sources." });
        if (id <= 0)
            return BadRequest(new { error = "Data Source ID must be greater than zero." });
        try
        {
            var result = await _bll.TestDataSourceConnectionAsync(id, ct);
            return result is null ? NotFound(new { error = "Data source not found." }) : Ok(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("data-sources/{id:int}/sync")]
    public async Task<IActionResult> SyncDataSource(int id, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to sync data sources." });
        if (id <= 0)
            return BadRequest(new { error = "Data Source ID must be greater than zero." });
        try
        {
            var result = await _bll.RunDataSourceSyncAsync(id, ct);
            return result is null ? NotFound(new { error = "Data source not found." }) : Ok(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpDelete("data-sources/{id:int}")]
    public async Task<IActionResult> DeleteDataSource(int id, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to delete data sources." });
        if (id <= 0)
            return BadRequest(new { error = "Data Source ID must be greater than zero." });
        try
        {
            var deleted = await _bll.DeleteDataSourceAsync(id, ct);
            return deleted ? Ok(new { ok = true }) : NotFound(new { error = "Data source not found." });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    private static ConnectorApiDefinition MapApiDto(int id, ConnectorApiDto req) => new()
    {
        Id = id,
        Name = req.Name ?? string.Empty,
        Protocol = req.Protocol ?? "REST JSON",
        BaseUrl = req.BaseUrl ?? string.Empty,
        AuthType = req.AuthType ?? "None",
        AccessKeyId = req.AccessKeyId,
        AccessMode = req.AccessMode ?? "Read-Only GET",
        ModuleKey = req.ModuleKey ?? "tasks",
        AllowedAgentsJson = req.AllowedAgentsJson ?? "[]",
        TimeoutSeconds = req.TimeoutSeconds ?? 30,
        HeadersJson = req.HeadersJson ?? "{}",
        Status = req.Status ?? "Healthy",
        Description = req.Description ?? string.Empty
    };

    private static ConnectorDataSourceDefinition MapDataSourceDto(int id, ConnectorDataSourceDto req) => new()
    {
        Id = id,
        Name = req.Name ?? string.Empty,
        Mode = req.Mode ?? "DB-to-DB Sync",
        ModuleKey = req.ModuleKey ?? "finance",
        Status = req.Status ?? "Healthy",
        SourceEngine = req.SourceEngine ?? "PostgreSQL",
        SourceHost = req.SourceHost ?? string.Empty,
        SourcePort = req.SourcePort ?? 5432,
        SourceDatabase = req.SourceDatabase ?? string.Empty,
        SourceUsername = req.SourceUsername ?? string.Empty,
        SslMode = req.SslMode ?? "Require",
        AllowedAgentsJson = req.AllowedAgentsJson ?? "[]",
        TargetDestination = req.TargetDestination ?? "AFISOL Hive DB",
        TargetEngine = req.TargetEngine ?? "PostgreSQL",
        TargetHost = req.TargetHost ?? string.Empty,
        TargetPort = req.TargetPort ?? 1433,
        TargetDatabase = req.TargetDatabase ?? string.Empty,
        TargetUsername = req.TargetUsername ?? string.Empty,
        SyncMode = req.SyncMode ?? "Incremental Watermark",
        Schedule = req.Schedule ?? "Manual",
        Mappings = req.Mappings?.Select(m => new ConnectorTableMapping
        {
            SourceTable = m.SourceTable ?? string.Empty,
            WatermarkColumn = m.WatermarkColumn ?? "id",
            TargetTable = m.TargetTable ?? string.Empty,
            Enabled = m.Enabled ?? true
        }).ToList() ?? new List<ConnectorTableMapping>()
    };

    public sealed record ConnectorApiDto(
        string? Name,
        string? Protocol,
        string? BaseUrl,
        string? AuthType,
        int? AccessKeyId,
        string? Secret,
        string? AccessMode,
        string? ModuleKey,
        string? AllowedAgentsJson,
        int? TimeoutSeconds,
        string? HeadersJson,
        string? Status,
        string? Description);

    public sealed record ConnectorMappingDto(
        string? SourceTable,
        string? WatermarkColumn,
        string? TargetTable,
        bool? Enabled);

    public sealed record ConnectorDataSourceDto(
        string? Name,
        string? Mode,
        string? ModuleKey,
        string? Status,
        string? SourceEngine,
        string? SourceHost,
        int? SourcePort,
        string? SourceDatabase,
        string? SourceUsername,
        string? SourcePassword,
        string? SslMode,
        string? AllowedAgentsJson,
        string? TargetDestination,
        string? TargetEngine,
        string? TargetHost,
        int? TargetPort,
        string? TargetDatabase,
        string? TargetUsername,
        string? TargetPassword,
        string? SyncMode,
        string? Schedule,
        List<ConnectorMappingDto>? Mappings);
}
