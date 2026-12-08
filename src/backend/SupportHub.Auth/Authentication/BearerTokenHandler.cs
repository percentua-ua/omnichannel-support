using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace SupportHub.Auth;

/// <summary>
/// <c>Authorization: Bearer &lt;token&gt;</c>, or <c>?access_token=</c> on <c>/hubs/**</c> only (AUTH-020): the service token,
/// or an access token checked against the session store on every request (AUTH-008).
/// </summary>
internal sealed class BearerTokenHandler(
    IOptionsMonitor<BearerTokenOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    SessionService sessions,
    AuthSettings settings) : AuthenticationHandler<BearerTokenOptions>(options, logger, encoder)
{
    private const string Prefix = "Bearer ";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var token = TokenOf();
        if (string.IsNullOrEmpty(token))
        {
            return AuthenticateResult.NoResult();
        }
        if (IsServiceToken(token))
        {
            var service = new ClaimsIdentity([new Claim(AuthSchemes.ServiceClaim, "knowledge-sync"), new Claim(ClaimTypes.Name, "service")], Scheme.Name);
            return Success(service);
        }
        if (await sessions.ValidateAccessTokenAsync(token, Context.RequestAborted) is not { } session)
        {
            return AuthenticateResult.Fail("Invalid, expired or revoked access token");
        }
        // Roles come from the configuration on every request; SessionService already rejects removed users.
        if (settings.Find(session.Email) is null)
        {
            return AuthenticateResult.Fail("Not a configured user");
        }
        return Success(new ClaimsIdentity(
            [new Claim(ClaimTypes.Email, session.Email), new Claim(ClaimTypes.Name, session.Name), new Claim(AuthSchemes.SessionClaim, session.Id)],
            Scheme.Name));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.Headers.WWWAuthenticate = "Bearer";
        return base.HandleChallengeAsync(properties);
    }

    private AuthenticateResult Success(ClaimsIdentity identity) =>
        AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));

    private string? TokenOf()
    {
        var header = Request.Headers.Authorization.ToString();
        if (header.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            return header[Prefix.Length..].Trim();
        }
        return Request.Path.StartsWithSegments("/hubs") ? Request.Query[AuthSchemes.HubTokenQuery].ToString() : null;
    }

    private bool IsServiceToken(string token)
    {
        var expected = Encoding.UTF8.GetBytes(Options.ServiceToken);
        return expected.Length > 0 && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(token), expected);
    }
}
