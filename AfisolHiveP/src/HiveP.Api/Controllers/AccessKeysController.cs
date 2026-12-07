using HiveP.Application.Interfaces;
using HiveP.BLL.Services;
using Microsoft.AspNetCore.Mvc;

namespace HiveP.Api.Controllers;

[ApiController]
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
        var key = await _keyBll.CreateAsync(req.AgentId, req.KeyName, req.ExpiresAt, req.SecretKey, ct);
        return Created($"/api/v2/access-keys/{key.Id}", key);
    }

    [HttpPost("{id:int}/revoke")]
    public async Task<IActionResult> Revoke(int id, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to revoke access keys." });
        await _keyBll.RevokeAsync(id, ct);
        return Ok(new { ok = true });
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to delete access keys." });
        await _keyBll.DeleteAsync(id, ct);
        return Ok(new { ok = true });
    }

    public sealed record CreateKeyDto(int AgentId, string KeyName, string ExpiresAt, string? SecretKey = null);
}
