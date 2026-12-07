using HiveP.Application.Interfaces;
using HiveP.DAL.Repositories;
using HiveP.Domain.Entities;
using HiveP.Domain.Enums;

namespace HiveP.BLL.Services;

public sealed class TaskBllService
{
    private readonly ITaskStore _tasks;
    private readonly StoredProcRepository? _spRepo;

    public TaskBllService(ITaskStore tasks, StoredProcRepository? spRepo = null)
    {
        _tasks = tasks;
        _spRepo = spRepo;
    }

    public Task<IReadOnlyList<ProjectTask>> GetAllAsync(CancellationToken ct = default)
        => _tasks.GetTasksAsync(ct);

    public Task<ProjectTask> CreateAsync(string title, TaskPriority priority, int? assigneeId, int startDay, int durationDays, int estimatedHours, CancellationToken ct = default)
        => _tasks.CreateTaskAsync(title, priority, assigneeId, startDay, durationDays, estimatedHours, ct: ct);

    public async Task<ProjectTask?> UpdateAsync(int id, TaskWorkflowStatus? status, int? assigneeId, int? startDay, int? durationDays, string? description = null, CancellationToken ct = default)
    {
        var updated = await _tasks.UpdateTaskAsync(id, status, assigneeId, startDay, durationDays, ct);
        if (updated is not null && _spRepo is not null)
        {
            await _spRepo.UpdateTaskAsync(id, status?.ToString().ToLowerInvariant(), description, assigneeId, ct);
        }
        return updated;
    }

    public Task<(IReadOnlyList<string> Changes, string Summary)> OptimizeWorkloadAsync(CancellationToken ct = default)
        => _tasks.OptimizeWorkloadAsync(ct);
}
