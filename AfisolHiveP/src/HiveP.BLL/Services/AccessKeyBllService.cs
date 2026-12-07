using HiveP.Application.Interfaces;
using HiveP.Domain.Entities;

namespace HiveP.BLL.Services;

public sealed class AccessKeyBllService
{
    private readonly IAccessKeyStore _keys;

    public AccessKeyBllService(IAccessKeyStore keys) => _keys = keys;

    public Task<IReadOnlyList<AgentAccessKey>> GetAllAsync(CancellationToken ct = default)
        => _keys.GetAccessKeysAsync(ct);

    public Task<AgentAccessKey> CreateAsync(int agentId, string keyName, string expiresAt, string? secretKey = null, CancellationToken ct = default)
        => _keys.CreateAccessKeyAsync(agentId, keyName, expiresAt, secretKey, ct);

    public Task RevokeAsync(int id, CancellationToken ct = default)
        => _keys.RevokeAccessKeyAsync(id, ct);

    public Task DeleteAsync(int id, CancellationToken ct = default)
        => _keys.DeleteAccessKeyAsync(id, ct);
}
