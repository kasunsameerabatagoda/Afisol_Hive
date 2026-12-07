using HiveP.Application.Interfaces;
using HiveP.Domain.Entities;

namespace HiveP.BLL.Services;

public sealed class AgentBllService
{
    private readonly IAgentStore _agents;

    public AgentBllService(IAgentStore agents) => _agents = agents;

    public Task<IReadOnlyList<AgentDefinition>> GetAllAsync(CancellationToken ct = default)
        => _agents.GetAgentsAsync(ct);

    public Task<AgentDefinition> SaveAsync(AgentDefinition agent, CancellationToken ct = default)
        => _agents.UpsertAgentAsync(agent, ct);

    public Task DeleteAsync(int id, CancellationToken ct = default)
        => _agents.DeleteAgentAsync(id, ct);
}
