using HiveP.Application.Interfaces;
using HiveP.DAL.Repositories;
using HiveP.Domain.Entities;

namespace HiveP.BLL.Services;

public sealed class AgentBllService
{
    private readonly IAgentStore _agents;
    private readonly StoredProcRepository? _spRepo;

    public AgentBllService(IAgentStore agents, StoredProcRepository? spRepo = null)
    {
        _agents = agents;
        _spRepo = spRepo;
    }

    public Task<IReadOnlyList<AgentDefinition>> GetAllAsync(CancellationToken ct = default)
        => _spRepo is not null ? _spRepo.GetAgentsAsync(ct) : _agents.GetAgentsAsync(ct);

    public async Task<AgentDefinition> SaveAsync(AgentDefinition agent, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(agent);

        var name = agent.Name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Agent Name is required.", nameof(agent));

        var endpointUrl = agent.EndpointUrl?.Trim() ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(endpointUrl))
        {
            if (!Uri.TryCreate(endpointUrl, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                throw new ArgumentException("Endpoint URL must be a valid http:// or https:// URL.", nameof(agent));
            }
        }

        agent.Name = name;
        agent.EndpointUrl = endpointUrl;
        agent.AgentType = string.IsNullOrWhiteSpace(agent.AgentType) ? "System Agent" : agent.AgentType.Trim();
        agent.OwnerName = string.IsNullOrWhiteSpace(agent.OwnerName) ? "Kasun" : agent.OwnerName.Trim();
        agent.Description = agent.Description?.Trim() ?? string.Empty;
        agent.Provider = string.IsNullOrWhiteSpace(agent.Provider) ? "AFISOL AI" : agent.Provider.Trim();

        return _spRepo is not null
            ? await _spRepo.UpsertAgentAsync(agent, ct)
            : await _agents.UpsertAgentAsync(agent, ct);
    }

    public Task DeleteAsync(int id, CancellationToken ct = default)
        => _spRepo is not null ? _spRepo.DeleteAgentAsync(id, ct) : _agents.DeleteAgentAsync(id, ct);
}
