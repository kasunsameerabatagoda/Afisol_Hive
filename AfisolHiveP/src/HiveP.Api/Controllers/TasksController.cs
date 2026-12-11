using HiveP.Api.Hubs;
using HiveP.Application.Interfaces;
using HiveP.BLL.Services;
using HiveP.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;

namespace HiveP.Api.Controllers;

[ApiController]
[Authorize]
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

        // Ownership: non-admins may only update their own assigned tasks and
        // may not reassign tasks to other users (prevents IDOR tampering).
        var existing = (await _taskBll.GetAllAsync(ct)).FirstOrDefault(t => t.Id == id);
        if (existing is null) return NotFound();
        var isAdmin = await _scopeEnforcer.IsAdminAsync(uid.Value, ct);
        if (!isAdmin)
        {
            if (existing.AssigneeId != uid.Value)
                return StatusCode(StatusCodes.Status403Forbidden, new { error = "You can only update tasks assigned to you." });
            if (req.AssigneeId is not null && req.AssigneeId != uid.Value)
                return StatusCode(StatusCodes.Status403Forbidden, new { error = "Only an admin can reassign tasks to other users." });
        }

        var updated = await _taskBll.UpdateAsync(id, req.Status, req.AssigneeId, req.StartDay, req.DurationDays, req.Description, ct);
        if (updated is null) return NotFound();

        // Notify only the involved users (caller, previous & new assignee) —
        // broadcasting task payloads to every connected client leaks data.
        var notifyIds = new HashSet<int> { uid.Value };
        if (existing.AssigneeId is not null) notifyIds.Add(existing.AssigneeId.Value);
        if (updated.AssigneeId is not null) notifyIds.Add(updated.AssigneeId.Value);
        foreach (var notifyId in notifyIds)
            await _hub.Clients.Group($"user:{notifyId}").SendAsync("TaskUpdated", updated, ct);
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
