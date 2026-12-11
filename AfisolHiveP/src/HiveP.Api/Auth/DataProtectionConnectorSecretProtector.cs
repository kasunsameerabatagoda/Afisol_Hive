using HiveP.Application.Interfaces;
using Microsoft.AspNetCore.DataProtection;

namespace HiveP.Api.Auth;

public sealed class DataProtectionConnectorSecretProtector : IConnectorSecretProtector
{
    private readonly IDataProtector _protector;

    public DataProtectionConnectorSecretProtector(IDataProtectionProvider provider)
    {
        _protector = provider.CreateProtector("AfisolHive.Connectors.Secrets.v1");
    }

    public string Protect(string plaintext) => _protector.Protect(plaintext);

    public string Unprotect(string ciphertext) => _protector.Unprotect(ciphertext);
}
