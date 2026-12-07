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
