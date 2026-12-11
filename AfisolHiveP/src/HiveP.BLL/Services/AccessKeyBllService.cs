using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using HiveP.Application.DTOs;
using HiveP.Application.Interfaces;
using HiveP.DAL.Repositories;
using HiveP.Domain.Entities;

namespace HiveP.BLL.Services;

public sealed class AccessKeyBllService
{
    private readonly IAccessKeyStore _keys;
    private readonly StoredProcRepository? _spRepo;
    private readonly IAccessKeySecretProtector? _protector;

    // Ciphertext marker: "enc1:" + base64(AES-GCM(nonce||tag||cipher)). Values
    // without the marker are legacy plaintext rows and are read through as-is
    // (and transparently re-encrypted the next time the key is updated).
    private const string CipherPrefix = "enc1:";

    public AccessKeyBllService(IAccessKeyStore keys, StoredProcRepository? spRepo = null, IAccessKeySecretProtector? protector = null)
    {
        _keys = keys;
        _spRepo = spRepo;
        _protector = protector;
    }

    private string? ProtectSecret(string? trimmedSecret)
    {
        if (string.IsNullOrWhiteSpace(trimmedSecret) || _protector is null) return trimmedSecret;
        return CipherPrefix + _protector.Protect(trimmedSecret);
    }

    private string? UnprotectSecret(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored)) return null;
        var value = stored.Trim();
        if (!value.StartsWith(CipherPrefix, StringComparison.Ordinal)) return value; // legacy plaintext
        if (_protector is null) return null; // cannot decrypt without a protector configured
        try
        {
            return _protector.Unprotect(value[CipherPrefix.Length..]);
        }
        catch
        {
            return null; // wrong key / corrupted ciphertext: never match
        }
    }

    public Task<IReadOnlyList<AgentAccessKey>> GetAllAsync(CancellationToken ct = default)
        => _spRepo is not null ? _spRepo.GetAccessKeysAsync(ct) : _keys.GetAccessKeysAsync(ct);

    public async Task<AgentAccessKey> CreateAsync(int agentId, string keyName, string expiresAt, string? secretKey = null, CancellationToken ct = default)
    {
        var (cleanKeyName, cleanExpires, cleanStatus) = ValidateInputs(agentId, keyName, expiresAt, "Active");
        var trimmedSecret = string.IsNullOrWhiteSpace(secretKey) ? null : secretKey.Trim();

        if (_spRepo is null)
            return await _keys.CreateAccessKeyAsync(agentId, cleanKeyName, cleanExpires, ProtectSecret(trimmedSecret), ct);

        var preview = ComputeTokenPreview(trimmedSecret);
        var createdAt = DateTime.UtcNow.ToString("MM/dd/yyyy, hh:mm tt");
        var created = await _spRepo.UpsertAccessKeyAsync(
            0,
            agentId,
            string.Empty,
            string.Empty,
            cleanKeyName,
            preview,
            ProtectSecret(trimmedSecret),
            createdAt,
            cleanExpires,
            cleanStatus,
            ct);

        return created ?? throw new InvalidOperationException("Failed to create access key.");
    }

    public async Task<AgentAccessKey?> UpdateAsync(int id, int agentId, string keyName, string expiresAt, string status, string? secretKey = null, CancellationToken ct = default)
    {
        if (id <= 0)
            throw new ArgumentException("Access Key ID must be greater than zero.", nameof(id));

        var (cleanKeyName, cleanExpires, cleanStatus) = ValidateInputs(agentId, keyName, expiresAt, status);
        var trimmedSecret = string.IsNullOrWhiteSpace(secretKey) ? null : secretKey.Trim();

        if (_spRepo is null)
            return await _keys.UpdateAccessKeyAsync(id, agentId, cleanKeyName, cleanExpires, cleanStatus, ProtectSecret(trimmedSecret), ct);

        var newPreview = trimmedSecret is not null ? ComputeTokenPreview(trimmedSecret) : null;
        return await _spRepo.UpsertAccessKeyAsync(
            id,
            agentId,
            string.Empty,
            string.Empty,
            cleanKeyName,
            newPreview,
            ProtectSecret(trimmedSecret),
            string.Empty,
            cleanExpires,
            cleanStatus,
            ct);
    }

    public Task<bool> RevokeAsync(int id, CancellationToken ct = default)
        => _spRepo is not null ? _spRepo.RevokeAccessKeyAsync(id, ct) : _keys.RevokeAccessKeyAsync(id, ct);

    public Task<bool> DeleteAsync(int id, CancellationToken ct = default)
        => _spRepo is not null ? _spRepo.DeleteAccessKeyAsync(id, ct) : _keys.DeleteAccessKeyAsync(id, ct);

    public async Task<string?> GetActiveSecretByIdAsync(int accessKeyId, CancellationToken ct = default)
    {
        if (accessKeyId <= 0) return null;

        var record = _spRepo is not null
            ? await _spRepo.GetAccessKeySecretRecordAsync(accessKeyId, ct)
            : await _keys.GetAccessKeySecretRecordAsync(accessKeyId, ct);

        if (record is null) return null;
        if (!string.Equals(record.Status, "Active", StringComparison.OrdinalIgnoreCase)) return null;
        if (IsExpired(record.ExpiresAt)) return null;
        return UnprotectSecret(record.SecretKey);
    }

    public async Task<McpBearerAuthContext?> ValidateBearerTokenAsync(string rawToken, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(rawToken)) return null;

        var trimmedToken = rawToken.Trim();
        var incomingHash = SHA256.HashData(Encoding.UTF8.GetBytes(trimmedToken));
        var activeRecords = _spRepo is not null
            ? await _spRepo.GetActiveAccessKeySecretsAsync(ct)
            : await _keys.GetActiveAccessKeySecretsAsync(ct);

        McpBearerAuthContext? matched = null;
        foreach (var entry in activeRecords)
        {
            var candidate = UnprotectSecret(entry.SecretKey);
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            var candidateHash = SHA256.HashData(Encoding.UTF8.GetBytes(candidate.Trim()));
            if (!CryptographicOperations.FixedTimeEquals(incomingHash, candidateHash)) continue;
            if (!string.Equals(entry.Status, "Active", StringComparison.OrdinalIgnoreCase)) continue;
            if (IsExpired(entry.ExpiresAt)) continue;
            matched ??= new McpBearerAuthContext(entry.Id, entry.AgentId, entry.AgentName);
        }

        return matched;
    }

    internal static bool IsExpired(string? expiresAt)
    {
        if (string.IsNullOrWhiteSpace(expiresAt)) return false;
        var raw = expiresAt.Trim();

        // Date-only formats remain valid through the end of that UTC day.
        if (DateTime.TryParseExact(
                raw,
                new[] { "yyyy-MM-dd", "MM/dd/yyyy", "M/d/yyyy" },
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var dateOnly))
        {
            return DateTime.UtcNow >= dateOnly.Date.AddDays(1);
        }

        if (DateTimeOffset.TryParse(
                raw,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal,
                out var dto))
        {
            return DateTimeOffset.UtcNow > dto;
        }

        return true;
    }

    private static (string KeyName, string ExpiresAt, string Status) ValidateInputs(int agentId, string keyName, string expiresAt, string status)
    {
        if (agentId <= 0)
            throw new ArgumentException("A valid Agent is required.", nameof(agentId));

        var cleanKeyName = keyName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(cleanKeyName))
            throw new ArgumentException("Key Name is required.", nameof(keyName));
        if (cleanKeyName.Length > 200)
            throw new ArgumentException("Key Name cannot exceed 200 characters.", nameof(keyName));

        var cleanStatus = string.IsNullOrWhiteSpace(status) ? "Active" : status.Trim();
        if (!string.Equals(cleanStatus, "Active", StringComparison.Ordinal) &&
            !string.Equals(cleanStatus, "Revoked", StringComparison.Ordinal))
        {
            throw new ArgumentException("Status must be Active or Revoked.", nameof(status));
        }

        var cleanExpires = expiresAt?.Trim() ?? string.Empty;
        return (cleanKeyName, cleanExpires, cleanStatus);
    }

    private static string ComputeTokenPreview(string? trimmedSecret)
    {
        if (!string.IsNullOrWhiteSpace(trimmedSecret))
            return trimmedSecret.Length > 4 ? $"{trimmedSecret[..4]}..." : "***";
        return $"ak_live_{RandomNumberGenerator.GetHexString(8).ToLowerInvariant()}...";
    }
}
