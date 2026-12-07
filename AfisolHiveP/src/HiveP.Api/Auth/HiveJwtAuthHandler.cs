using System.Security.Claims;
using System.Text.Encodings.Web;
using HiveP.Application.Interfaces;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace HiveP.Api.Auth;

/// <summary>
/// Custom JWT AuthenticationHandler enabling [Authorize] and SignalR Context.UserIdentifier (E4).
/// </summary>
public sealed class HiveJwtAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    private readonly IJwtTokenService _jwt;

    public HiveJwtAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        IJwtTokenService jwt) : base(options, logger, encoder)
    {
        _jwt = jwt;
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var auth = Request.Headers.Authorization.ToString();
        var token = auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? auth["Bearer ".Length..].Trim()
            : (Request.Path.StartsWithSegments("/hubs/chat") ? Request.Query["access_token"].ToString() : "");

        if (string.IsNullOrWhiteSpace(token))
            return Task.FromResult(AuthenticateResult.NoResult());

        var uid = _jwt.ValidateToken(token);
        if (uid is null)
            return Task.FromResult(AuthenticateResult.Fail("Invalid or expired token."));

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, uid.Value.ToString())
        };
        var identity = new ClaimsIdentity(claims, Scheme.Name);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
