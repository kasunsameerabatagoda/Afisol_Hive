using HiveP.Application.Interfaces;
using HiveP.BLL.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HiveP.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v2/access-keys")]
public sealed class AccessKeysController : ControllerBase
{
    private readonly AccessKeyBllService _keyBll;
    private readonly IScopeEnforcer _scopeEnforcer;
    private readonly IJwtTokenService _jwt;

    public AccessKeysController(AccessKeyBllService keyBll, IScopeEnforcer scopeEnforcer, IJwtTokenService jwt)
    {
        _keyBll = keyBll;
        _scopeEnforcer = scopeEnforcer;
        _jwt = jwt;
    }

    private int? CurrentUserId()
    {
        var auth = Request.Headers.Authorization.ToString();
        var token = auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? auth["Bearer ".Length..].Trim() : "";
        return string.IsNullOrWhiteSpace(token) ? null : _jwt.ValidateToken(token);
    }

    [HttpGet]
    public async Task<IActionResult> GetAll(CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to view access keys." });
        return Ok(await _keyBll.GetAllAsync(ct));
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateKeyDto req, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to create access keys." });
        try
        {
            var key = await _keyBll.CreateAsync(req.AgentId, req.KeyName, req.ExpiresAt, req.SecretKey, ct);
            return Created($"/api/v2/access-keys/{key.Id}", key);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPatch("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateKeyDto req, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to update access keys." });
        if (id <= 0)
            return BadRequest(new { error = "Access Key ID must be greater than zero." });
        try
        {
            var updated = await _keyBll.UpdateAsync(id, req.AgentId, req.KeyName, req.ExpiresAt, req.Status, req.SecretKey, ct);
            return updated is null
                ? NotFound(new { error = "Access key not found." })
                : Ok(updated);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("{id:int}/revoke")]
    public async Task<IActionResult> Revoke(int id, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to revoke access keys." });
        if (id <= 0)
            return BadRequest(new { error = "Access Key ID must be greater than zero." });
        var revoked = await _keyBll.RevokeAsync(id, ct);
        return revoked ? Ok(new { ok = true }) : NotFound(new { error = "Access key not found." });
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to delete access keys." });
        if (id <= 0)
            return BadRequest(new { error = "Access Key ID must be greater than zero." });
        var deleted = await _keyBll.DeleteAsync(id, ct);
        return deleted ? Ok(new { ok = true }) : NotFound(new { error = "Access key not found." });
    }

    public sealed record CreateKeyDto(int AgentId, string KeyName, string ExpiresAt, string? SecretKey = null);
    public sealed record UpdateKeyDto(int AgentId, string KeyName, string ExpiresAt, string Status = "Active", string? SecretKey = null);
}
