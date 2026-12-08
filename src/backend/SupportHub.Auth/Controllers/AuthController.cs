using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using SupportHub.Common.Dtos;

namespace SupportHub.Auth;

/// <summary>Sign-in, token refresh and sign-out (AUTH-001..007). Called by the browser, never through the tunnel.</summary>
[ApiController]
[AllowAnonymous]
[Tags("Auth")]
public sealed class AuthController(SessionService sessions, IAuthenticationSchemeProvider schemes) : ControllerBase
{
    public const string NotConfiguredPath = "/login?error=google-not-configured";

    [HttpGet("auth/login")]
    [ApiExplorerSettings(IgnoreApi = true)]
    public async Task<IResult> Login(string? returnUrl, bool selectAccount = false)
    {
        if (await schemes.GetSchemeAsync(AuthSchemes.Google) is null)
        {
            return Results.Redirect(NotConfiguredPath);
        }
        var properties = new GoogleChallengeProperties { RedirectUri = ReturnUrls.Local(returnUrl) };
        if (selectAccount)
        {
            properties.Prompt = "select_account";
        }
        return Results.Challenge(properties, [AuthSchemes.Google]);
    }

    /// <summary>Exchanges the refresh cookie for an access token, rotating the refresh token (AUTH-005..007).</summary>
    [HttpPost("auth/refresh")]
    public async Task<Results<Ok<AccessTokenDto>, UnauthorizedHttpResult, ProblemHttpResult>> Refresh(CancellationToken ct)
    {
        if (MissingRequestedWith() is { } problem)
        {
            return problem;
        }
        var result = await sessions.RefreshAsync(RefreshCookie.Read(Request), ct);
        if (result.Tokens is not { } tokens)
        {
            RefreshCookie.Clear(HttpContext);
            return TypedResults.Unauthorized();
        }
        if (tokens.RefreshToken is { } refreshToken)
        {
            RefreshCookie.Set(HttpContext, refreshToken, tokens.RefreshExpiresAt);
        }
        Response.Headers.CacheControl = "no-store";
        return TypedResults.Ok(new AccessTokenDto(tokens.AccessToken, tokens.AccessExpiresAt));
    }

    [HttpPost("auth/logout")]
    public async Task<Results<NoContent, ProblemHttpResult>> Logout(CancellationToken ct)
    {
        if (MissingRequestedWith() is { } problem)
        {
            return problem;
        }
        await sessions.LogoutAsync(RefreshCookie.Read(Request), ct);
        RefreshCookie.Clear(HttpContext);
        return TypedResults.NoContent();
    }

    /// <summary>AUTH-025: the cookie is SameSite=Strict already; a custom header also needs a CORS preflight nobody grants.</summary>
    private ProblemHttpResult? MissingRequestedWith() =>
        Request.Headers[AuthSchemes.RequestedWithHeader] == AuthSchemes.RequestedWithValue
            ? null
            : TypedResults.Problem($"The {AuthSchemes.RequestedWithHeader}: {AuthSchemes.RequestedWithValue} header is required.", statusCode: StatusCodes.Status403Forbidden);
}
