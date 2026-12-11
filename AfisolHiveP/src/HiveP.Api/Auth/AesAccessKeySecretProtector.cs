using System.Security.Cryptography;
using System.Text;
using HiveP.Application.Interfaces;

namespace HiveP.Api.Auth;

/// <summary>
/// AES-GCM protector for agent/MCP access-key secrets at rest.
/// The key is derived (SHA-256) from HIVEP_JWT_SECRET — the same env secret both
/// launchers provide — so ciphertexts remain decryptable regardless of which
/// Windows account launches the app. Rotate HIVEP_JWT_SECRET and previously
/// stored access-key secrets must be re-created. Without a configured secret
/// (local development only) an ephemeral per-process key is used.
/// </summary>
public sealed class AesAccessKeySecretProtector : IAccessKeySecretProtector
{
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly byte[] _key;

    public AesAccessKeySecretProtector()
    {
        var secret = Environment.GetEnvironmentVariable("HIVEP_JWT_SECRET");
        _key = !string.IsNullOrWhiteSpace(secret) && Encoding.UTF8.GetByteCount(secret) >= 32
            ? SHA256.HashData(Encoding.UTF8.GetBytes(secret))
            : RandomNumberGenerator.GetBytes(32);
    }

    public string Protect(string plaintext)
    {
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var plain = Encoding.UTF8.GetBytes(plaintext);
        var cipher = new byte[plain.Length];
        var tag = new byte[TagSize];
        using var aes = new AesGcm(_key, TagSize);
        aes.Encrypt(nonce, plain, cipher, tag);
        var packed = new byte[NonceSize + TagSize + cipher.Length];
        Buffer.BlockCopy(nonce, 0, packed, 0, NonceSize);
        Buffer.BlockCopy(tag, 0, packed, NonceSize, TagSize);
        Buffer.BlockCopy(cipher, 0, packed, NonceSize + TagSize, cipher.Length);
        return Convert.ToBase64String(packed);
    }

    public string Unprotect(string ciphertext)
    {
        var packed = Convert.FromBase64String(ciphertext);
        if (packed.Length < NonceSize + TagSize)
            throw new CryptographicException("Ciphertext too short.");
        var nonce = packed.AsSpan(0, NonceSize);
        var tag = packed.AsSpan(NonceSize, TagSize);
        var cipher = packed.AsSpan(NonceSize + TagSize);
        var plain = new byte[cipher.Length];
        using var aes = new AesGcm(_key, TagSize);
        aes.Decrypt(nonce, cipher, tag, plain);
        return Encoding.UTF8.GetString(plain);
    }
}
