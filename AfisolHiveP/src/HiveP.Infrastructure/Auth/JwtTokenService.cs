using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HiveP.Application.Interfaces;
using HiveP.Domain.Entities;

namespace HiveP.Infrastructure.Auth;

/// <summary>
/// HMAC-SHA256 JWT token service. Requires secretKey or HIVEP_JWT_SECRET (&gt;= 32 bytes) with zero hardcoded fallback secrets (E3).
/// </summary>
public sealed class JwtTokenService : IJwtTokenService
{
    private const string Issuer = "afisol-hive";
    private const string Audience = "afisol-hive-clients";
    private readonly byte[] _secret;
    // SHA-256 hash of revoked token -> its expiry. In-memory per instance;
    // logout revokes the presented token until it would have expired anyway.
    private readonly ConcurrentDictionary<string, DateTimeOffset> _revoked = new();

    public JwtTokenService(string? secretKey = null)
    {
        var key = !string.IsNullOrWhiteSpace(secretKey)
            ? secretKey
            : Environment.GetEnvironmentVariable("HIVEP_JWT_SECRET");

        if (string.IsNullOrWhiteSpace(key) || Encoding.UTF8.GetByteCount(key) < 32)
            throw new InvalidOperationException("HIVEP_JWT_SECRET environment variable (at least 32 bytes) must be configured.");

        _secret = Encoding.UTF8.GetBytes(key);
    }

    public string IssueToken(User user)
    {
        var header = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new { alg = "HS256", typ = "JWT" }));
        var exp = DateTimeOffset.UtcNow.AddHours(12).ToUnixTimeSeconds();
        var payload = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new
        {
            sub = user.Id.ToString(),
            name = user.DisplayName,
            role = user.Role.ToString(),
            iss = Issuer,
            aud = Audience,
            exp
        }));
        var sig = Sign($"{header}.{payload}");
        return $"{header}.{payload}.{sig}";
    }

    public int? ValidateToken(string token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        var parts = token.Split('.');
        if (parts.Length != 3) return null;

        try
        {
            if (_revoked.TryGetValue(HashToken(token), out var revokedUntil))
            {
                if (revokedUntil > DateTimeOffset.UtcNow) return null;
                _revoked.TryRemove(HashToken(token), out _);
            }

            var expected = Sign($"{parts[0]}.{parts[1]}");
            var expectedBytes = Encoding.ASCII.GetBytes(expected);
            var actualBytes = Encoding.ASCII.GetBytes(parts[2]);
            if (expectedBytes.Length != actualBytes.Length
                || !CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes))
                return null;

            var json = JsonDocument.Parse(FromBase64Url(parts[1])).RootElement;
            if (!json.TryGetProperty("exp", out var expEl) || expEl.GetInt64() < DateTimeOffset.UtcNow.ToUnixTimeSeconds())
                return null;

            if (!json.TryGetProperty("iss", out var issEl) || issEl.GetString() != Issuer)
                return null;
            if (!json.TryGetProperty("aud", out var audEl) || audEl.GetString() != Audience)
                return null;

            return json.TryGetProperty("sub", out var subEl) && int.TryParse(subEl.GetString(), out var uid) ? uid : null;
        }
        catch
        {
            return null;
        }
    }

    public void RevokeToken(string token)
    {
        if (string.IsNullOrWhiteSpace(token)) return;
        // Keep the revocation until the token's own exp (bounded memory growth:
        // entries are purged lazily in ValidateToken and opportunistically here).
        var until = DateTimeOffset.UtcNow.AddHours(12);
        try
        {
            var parts = token.Split('.');
            if (parts.Length == 3)
            {
                var json = JsonDocument.Parse(FromBase64Url(parts[1])).RootElement;
                if (json.TryGetProperty("exp", out var expEl))
                    until = DateTimeOffset.FromUnixTimeSeconds(expEl.GetInt64());
            }
        }
        catch { /* fall back to the default 12h window */ }

        _revoked[HashToken(token)] = until;
        var now = DateTimeOffset.UtcNow;
        foreach (var kv in _revoked)
        {
            if (kv.Value <= now) _revoked.TryRemove(kv.Key, out _);
        }
    }

    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private string Sign(string data)
    {
        using var hmac = new HMACSHA256(_secret);
        return Base64Url(hmac.ComputeHash(Encoding.UTF8.GetBytes(data)));
    }

    private static string Base64Url(byte[] bytes)
        => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromBase64Url(string s)
    {
        var padded = s.Replace('-', '+').Replace('_', '/');
        while (padded.Length % 4 != 0) padded += '=';
        return Convert.FromBase64String(padded);
    }
}
