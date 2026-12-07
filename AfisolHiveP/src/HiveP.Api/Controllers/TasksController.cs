using HiveP.Api.Hubs;
using HiveP.Application.Interfaces;
using HiveP.BLL.Services;
using HiveP.Domain.Enums;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;

namespace HiveP.Api.Controllers;

[ApiController]
[Route("api/v2/tasks")]
public sealed class TasksController : ControllerBase
{
    private readonly TaskBllService _taskBll;
    private readonly IScopeEnforcer _scopeEnforcer;
    private readonly IJwtTokenService _jwt;
    private readonly IHubContext<ChatHub> _hub;

    public TasksController(TaskBllService taskBll, IScopeEnforcer scopeEnforcer, IJwtTokenService jwt, IHubContext<ChatHub> hub)
    {
        _taskBll = taskBll;
        _scopeEnforcer = scopeEnforcer;
        _jwt = jwt;
        _hub = hub;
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
        var check = await _scopeEnforcer.EnforceUserActionAsync(uid.Value, "tasks", "read", "List tasks", ct: ct);
        if (!check.IsAllowed)
            return StatusCode(StatusCodes.Status403Forbidden, new { error = check.BlockedResponse });

        var all = await _taskBll.GetAllAsync(ct);
        if (await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return Ok(all);

        return Ok(all.Where(t => t.AssigneeId == uid.Value).ToList());
    }

    [HttpPatch("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateTaskDto req, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        var check = await _scopeEnforcer.EnforceUserActionAsync(uid.Value, "tasks", "update", $"Update task #{id}", ct: ct);
        if (!check.IsAllowed)
            return StatusCode(StatusCodes.Status403Forbidden, new { error = check.BlockedResponse });

        var updated = await _taskBll.UpdateAsync(id, req.Status, req.AssigneeId, req.StartDay, req.DurationDays, req.Description, ct);
        if (updated is null) return NotFound();
        await _hub.Clients.All.SendAsync("TaskUpdated", updated, ct);
        return Ok(updated);
    }

    [HttpPost("optimize-workload")]
    public async Task<IActionResult> Optimize(CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        var check = await _scopeEnforcer.EnforceUserActionAsync(uid.Value, "tasks", "executeTools", "Optimize team workload", ct: ct);
        if (!check.IsAllowed)
            return StatusCode(StatusCodes.Status403Forbidden, new { error = check.BlockedResponse });

        var (changes, summary) = await _taskBll.OptimizeWorkloadAsync(ct);
        await _hub.Clients.All.SendAsync("WorkloadOptimized", new { changes, summary }, ct);
        return Ok(new { changes, summary });
    }

    public sealed record UpdateTaskDto(TaskWorkflowStatus? Status, int? AssigneeId, int? StartDay, int? DurationDays, string? Description);
}
