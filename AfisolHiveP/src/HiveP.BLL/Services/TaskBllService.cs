using HiveP.Application.Interfaces;
using HiveP.DAL.Repositories;
using HiveP.Domain.Entities;
using HiveP.Domain.Enums;

namespace HiveP.BLL.Services;

public sealed class TaskBllService
{
    private readonly ITaskStore _tasks;

    public TaskBllService(ITaskStore tasks, StoredProcRepository? _ = null)
    {
        _tasks = tasks;
    }

    public Task<IReadOnlyList<ProjectTask>> GetAllAsync(CancellationToken ct = default)
        => _tasks.GetTasksAsync(ct);

    public Task<ProjectTask> CreateAsync(string title, TaskPriority priority, int? assigneeId, int startDay, int durationDays, int estimatedHours, CancellationToken ct = default)
        => _tasks.CreateTaskAsync(title, priority, assigneeId, startDay, durationDays, estimatedHours, ct: ct);

    public Task<ProjectTask?> UpdateAsync(int id, TaskWorkflowStatus? status, int? assigneeId, int? startDay, int? durationDays, string? description = null, CancellationToken ct = default)
        => _tasks.UpdateTaskAsync(id, status, assigneeId, startDay, durationDays, ct);

    public Task<(IReadOnlyList<string> Changes, string Summary)> OptimizeWorkloadAsync(CancellationToken ct = default)
        => _tasks.OptimizeWorkloadAsync(ct);
}
