using HiveP.Application.Interfaces;
using HiveP.BLL.Services;
using HiveP.Domain.Entities;
using Microsoft.AspNetCore.Mvc;

namespace HiveP.Api.Controllers;

[ApiController]
[Route("api/v2/agents")]
public sealed class AgentsController : ControllerBase
{
    private readonly AgentBllService _agentBll;
    private readonly IScopeEnforcer _scopeEnforcer;
    private readonly IJwtTokenService _jwt;

    public AgentsController(AgentBllService agentBll, IScopeEnforcer scopeEnforcer, IJwtTokenService jwt)
    {
        _agentBll = agentBll;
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
        if (CurrentUserId() is null) return Unauthorized();
        return Ok(await _agentBll.GetAllAsync(ct));
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] AgentDto req, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to create agents." });
        var agent = new AgentDefinition
        {
            Name = req.Name,
            AgentType = req.AgentType,
            OwnerName = req.OwnerName ?? "Kasun",
            Description = req.Description,
            Provider = req.Provider,
            EndpointUrl = req.EndpointUrl,
            IsEnabled = req.IsEnabled
        };
        return Created($"/api/v2/agents/{agent.Id}", await _agentBll.SaveAsync(agent, ct));
    }

    [HttpPatch("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] AgentDto req, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to update agents." });
        var agent = new AgentDefinition
        {
            Id = id,
            Name = req.Name,
            AgentType = req.AgentType,
            OwnerName = req.OwnerName ?? "Kasun",
            Description = req.Description,
            Provider = req.Provider,
            EndpointUrl = req.EndpointUrl,
            IsEnabled = req.IsEnabled
        };
        return Ok(await _agentBll.SaveAsync(agent, ct));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to delete agents." });
        await _agentBll.DeleteAsync(id, ct);
        return Ok(new { ok = true });
    }

    public sealed record AgentDto(string Name, string AgentType, string? OwnerName, string Description, string Provider, string EndpointUrl, bool IsEnabled);
}
