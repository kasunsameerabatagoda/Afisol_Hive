using HiveP.Application.DTOs;
using HiveP.Application.Interfaces;
using HiveP.BLL.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace HiveP.Api.Controllers;

/// <summary>
/// Admin-only Permission &amp; Scope management controller.
/// Strictly follows AGENT.md: delegates exclusively to BLL (PermissionBllService).
/// </summary>
[ApiController]
[Authorize]
[Route("api/v2/permissions")]
public sealed class PermissionsController : ControllerBase
{
    private readonly PermissionBllService _permBll;
    private readonly IJwtTokenService _jwt;

    public PermissionsController(PermissionBllService permBll, IJwtTokenService jwt)
    {
        _permBll = permBll;
        _jwt = jwt;
    }

    private int? CurrentUserId()
    {
        var auth = Request.Headers.Authorization.ToString();
        var token = auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? auth["Bearer ".Length..].Trim()
            : "";
        return string.IsNullOrWhiteSpace(token) ? null : _jwt.ValidateToken(token);
    }

    [HttpGet("scopes")]
    public async Task<IActionResult> GetScopes([FromQuery] string targetType = "Agent", CancellationToken ct = default)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _permBll.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to manage Permission & Scope." });

        try
        {
            return Ok(await _permBll.GetScopesAsync(targetType, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpGet("kpis")]
    public async Task<IActionResult> GetKpis([FromQuery] int hours = 24, CancellationToken ct = default)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _permBll.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required." });

        return Ok(await _permBll.GetKpisAsync(hours, ct));
    }

    [HttpGet("audit-logs")]
    public async Task<IActionResult> GetAuditLogs([FromQuery] int limit = 50, CancellationToken ct = default)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _permBll.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required." });

        return Ok(await _permBll.GetAuditLogsAsync(limit, ct));
    }

    [HttpPut("scopes/{targetType}/{targetId:int}")]
    public async Task<IActionResult> UpsertScope(
        string targetType,
        int targetId,
        [FromBody] UpsertPermissionScopeDto req,
        CancellationToken ct = default)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _permBll.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required." });

        try
        {
            var saved = await _permBll.UpsertScopeAsync(targetType, targetId, uid.Value, req, ct);
            return Ok(saved);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { error = ex.Message });
        }
    }

    [HttpPost("test")]
    [EnableRateLimiting("SensitiveLimiter")]
    public async Task<IActionResult> TestScope([FromBody] ScopeTestRequestDto req, CancellationToken ct = default)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _permBll.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required." });

        return Ok(await _permBll.SimulateScopeAsync(req, ct));
    }
}
