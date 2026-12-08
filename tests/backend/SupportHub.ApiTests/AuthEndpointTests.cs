using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SupportHub.Auth;
using SupportHub.Common.Dtos;

namespace SupportHub.ApiTests;

/// <summary>/auth/login, /auth/refresh, /auth/logout and the SuperAdmin session endpoints.</summary>
public sealed class AuthEndpointTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly Dictionary<string, string?> GoogleSettings = new()
    {
        ["Auth:Google:ClientId"] = "test-client-id",
        ["Auth:Google:ClientSecret"] = "test-client-secret"
    };

    [Fact]
    [Trait("Req", "AUTH-002")]
    public async Task Login_without_google_configuration_explains_it()
    {
        using var client = Browser(factory);

        using var response = await client.GetAsync(new Uri("/auth/login?returnUrl=/t/bags/inbox", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/login?error=google-not-configured", response.Headers.Location?.OriginalString);
    }

    [Fact]
    [Trait("Req", "AUTH-001")]
    public async Task Login_challenges_google_and_returns_to_the_local_path()
    {
        await using var google = new ApiFactory { Settings = GoogleSettings };
        using var client = Browser(google);

        using var response = await client.GetAsync(new Uri("/auth/login?returnUrl=%2Ft%2Fbags%2Fjobs&selectAccount=true", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!;
        Assert.Equal("accounts.google.com", location.Host);
        Assert.Contains("prompt=select_account", location.Query, StringComparison.Ordinal);
        Assert.Contains("redirect_uri=http%3A%2F%2Flocalhost%2Fsignin-google", location.Query, StringComparison.Ordinal);
        Assert.Equal("/t/bags/jobs", ReturnUrlInState(google, location));
    }

    [Theory]
    [Trait("Req", "AUTH-001")]
    [InlineData("https://evil.example/")]
    [InlineData("//evil.example/")]
    [InlineData("/\\evil.example")]
    [InlineData("javascript:alert(1)")]
    public async Task Login_never_redirects_to_another_site(string returnUrl)
    {
        await using var google = new ApiFactory { Settings = GoogleSettings };
        using var client = Browser(google);

        using var response = await client.GetAsync(new Uri($"/auth/login?returnUrl={Uri.EscapeDataString(returnUrl)}", UriKind.Relative), Ct);

        Assert.Equal("/", ReturnUrlInState(google, response.Headers.Location!));
    }

    [Fact]
    [Trait("Req", "AUTH-025")]
    public async Task Refresh_and_logout_need_the_requested_with_header()
    {
        var tokens = await factory.SignInAsync(ApiFactory.PerfumeOperator);
        using var client = Browser(factory);

        using var refresh = new HttpRequestMessage(HttpMethod.Post, new Uri("/auth/refresh", UriKind.Relative));
        refresh.Headers.Add("Cookie", $"{AuthSchemes.RefreshCookie}={tokens.RefreshToken}");
        using var refreshed = await client.SendAsync(refresh, Ct);
        using var logout = new HttpRequestMessage(HttpMethod.Post, new Uri("/auth/logout", UriKind.Relative));
        logout.Headers.Add("Cookie", $"{AuthSchemes.RefreshCookie}={tokens.RefreshToken}");
        using var loggedOut = await client.SendAsync(logout, Ct);

        Assert.Equal(HttpStatusCode.Forbidden, refreshed.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, loggedOut.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(client, tokens.RefreshToken)).Status);
    }

    [Fact]
    [Trait("Req", "AUTH-005")]
    public async Task Refresh_rotates_the_refresh_token_and_issues_an_access_token()
    {
        var tokens = await factory.SignInAsync(ApiFactory.PerfumeOperator);
        using var client = Browser(factory);

        var result = await RefreshAsync(client, tokens.RefreshToken);

        Assert.Equal(HttpStatusCode.OK, result.Status);
        Assert.NotNull(result.AccessToken);
        Assert.NotEqual(tokens.AccessToken, result.AccessToken!.AccessToken);
        Assert.Equal(factory.Clock.GetUtcNow().UtcDateTime.AddMinutes(15), result.AccessToken.ExpiresAt);
        var cookie = Assert.Single(result.SetCookies);
        Assert.StartsWith($"{AuthSchemes.RefreshCookie}=", cookie, StringComparison.Ordinal);
        Assert.DoesNotContain(tokens.RefreshToken!, cookie, StringComparison.Ordinal);
        Assert.Contains("path=/auth", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.OK, await MeStatusAsync(result.AccessToken.AccessToken));

        var next = await RefreshAsync(client, NewRefreshToken(result));
        Assert.Equal(HttpStatusCode.OK, next.Status);
    }

    [Fact]
    [Trait("Req", "AUTH-006")]
    public async Task Reusing_a_rotated_refresh_token_revokes_the_session()
    {
        await using var app = new ApiFactory();
        var tokens = await app.SignInAsync(ApiFactory.PerfumeOperator);
        using var client = Browser(app);
        var rotated = await RefreshAsync(client, tokens.RefreshToken);

        app.Clock.Advance(SessionService.RotationGrace + TimeSpan.FromSeconds(1));
        var reuse = await RefreshAsync(client, tokens.RefreshToken);

        Assert.Equal(HttpStatusCode.Unauthorized, reuse.Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(client, NewRefreshToken(rotated))).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, await MeStatusAsync(rotated.AccessToken!.AccessToken, app));
        Assert.DoesNotContain(app.Sessions.Tokens, t => t.Hash == SessionService.Hash(NewRefreshToken(rotated)) || t.Hash == SessionService.Hash(tokens.RefreshToken!));
    }

    [Fact]
    [Trait("Req", "AUTH-007")]
    public async Task A_refresh_right_after_a_rotation_gets_an_access_token_but_no_new_refresh_token()
    {
        var tokens = await factory.SignInAsync(ApiFactory.PerfumeOperator);
        using var client = Browser(factory);
        var first = await RefreshAsync(client, tokens.RefreshToken);

        var second = await RefreshAsync(client, tokens.RefreshToken);

        Assert.Equal(HttpStatusCode.OK, second.Status);
        Assert.Empty(second.SetCookies);
        Assert.Equal(HttpStatusCode.OK, await MeStatusAsync(second.AccessToken!.AccessToken));
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(client, NewRefreshToken(first))).Status);
    }

    [Fact]
    [Trait("Req", "AUTH-005")]
    public async Task Expired_or_unknown_refresh_tokens_are_401_and_clear_the_cookie()
    {
        await using var app = new ApiFactory();
        var tokens = await app.SignInAsync(ApiFactory.PerfumeOperator);
        using var client = Browser(app);

        var unknown = await RefreshAsync(client, "unknown");
        var missing = await RefreshAsync(client, null);
        app.Clock.Advance(TimeSpan.FromDays(7));
        var expired = await RefreshAsync(client, tokens.RefreshToken);

        Assert.All([unknown, missing, expired], r => Assert.Equal(HttpStatusCode.Unauthorized, r.Status));
        Assert.Contains("expires=Thu, 01 Jan 1970", Assert.Single(unknown.SetCookies), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    [Trait("Req", "AUTH-004")]
    public async Task Logout_revokes_the_session()
    {
        var tokens = await factory.SignInAsync(ApiFactory.PerfumeOperator);
        using var client = Browser(factory);

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/auth/logout", UriKind.Relative));
        request.Headers.Add(AuthSchemes.RequestedWithHeader, AuthSchemes.RequestedWithValue);
        request.Headers.Add("Cookie", $"{AuthSchemes.RefreshCookie}={tokens.RefreshToken}");
        using var response = await client.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Contains("expires=Thu, 01 Jan 1970", response.Headers.GetValues("Set-Cookie").Single(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.Unauthorized, await MeStatusAsync(tokens.AccessToken));
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(client, tokens.RefreshToken)).Status);
    }

    [Fact]
    [Trait("Req", "AUTH-027")]
    public async Task A_super_admin_lists_and_revokes_sessions()
    {
        await using var app = new ApiFactory();
        var operatorSession = await app.SignInAsync(ApiFactory.PerfumeOperator);
        var managerSessions = new[] { await app.SignInAsync(ApiFactory.BagsAdmin), await app.SignInAsync(ApiFactory.BagsAdmin) };
        using var admin = await app.ClientAsAsync(ApiFactory.SuperAdmin);

        var sessions = await admin.GetFromJsonAsync<List<SessionDto>>("/api/auth/sessions", AuthorizationTests.Json, Ct) ?? [];
        Assert.Equal(2, sessions.Count(s => s.Email == ApiFactory.BagsAdmin));
        var operatorRow = Assert.Single(sessions, s => s.Email == ApiFactory.PerfumeOperator);
        Assert.Equal("tests", operatorRow.UserAgent);

        using (var revoked = await admin.DeleteAsync(new Uri($"/api/auth/sessions/{operatorRow.Id}", UriKind.Relative), Ct))
        {
            Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);
        }
        using (var again = await admin.DeleteAsync(new Uri($"/api/auth/sessions/{operatorRow.Id}", UriKind.Relative), Ct))
        {
            Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
        }
        using var byEmail = await admin.PostAsJsonAsync(new Uri("/api/auth/sessions/revoke-user", UriKind.Relative), new RevokeUserSessionsRequest("Manager@Example.test"), Ct);
        var count = await byEmail.Content.ReadFromJsonAsync<RevokedSessionsDto>(Ct);

        Assert.Equal(2, count!.Revoked);
        Assert.Equal(HttpStatusCode.Unauthorized, await MeStatusAsync(operatorSession.AccessToken, app));
        foreach (var session in managerSessions)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, await MeStatusAsync(session.AccessToken, app));
        }
        var remaining = await admin.GetFromJsonAsync<List<SessionDto>>("/api/auth/sessions", AuthorizationTests.Json, Ct) ?? [];
        Assert.All(remaining, s => Assert.Equal(ApiFactory.SuperAdmin, s.Email));
    }

    [Fact]
    [Trait("Req", "AUTH-027")]
    public async Task Revoking_a_user_takes_the_email_from_the_body_only()
    {
        await using var app = new ApiFactory();
        var operatorSession = await app.SignInAsync(ApiFactory.PerfumeOperator);
        using var admin = await app.ClientAsAsync(ApiFactory.SuperAdmin);

        using var empty = await admin.PostAsJsonAsync(new Uri("/api/auth/sessions/revoke-user", UriKind.Relative), new RevokeUserSessionsRequest(" "), Ct);
        using var inQuery = await admin.DeleteAsync(new Uri($"/api/auth/sessions?email={Uri.EscapeDataString(ApiFactory.PerfumeOperator)}", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.False(inQuery.IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.OK, await MeStatusAsync(operatorSession.AccessToken, app));
    }

    [Theory]
    [Trait("Req", "AUTH-027")]
    [InlineData("GET", "/api/auth/sessions")]
    [InlineData("DELETE", "/api/auth/sessions/0123456789abcdef0123456789abcdef")]
    [InlineData("POST", "/api/auth/sessions/revoke-user")]
    public async Task Only_super_admins_manage_sessions(string method, string path)
    {
        using var manager = await factory.ClientAsAsync(ApiFactory.BagsAdmin);

        using var response = await manager.SendAsync(new HttpRequestMessage(new HttpMethod(method), new Uri(path, UriKind.Relative))
        {
            Content = method == "POST" ? JsonContent.Create(new RevokeUserSessionsRequest(ApiFactory.PerfumeOperator)) : null
        }, Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    /// <summary>A client like a browser that does not follow redirects, without any token.</summary>
    private static HttpClient Browser(ApiFactory app)
    {
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });
        client.DefaultRequestHeaders.Authorization = null;
        return client;
    }

    private static async Task<RefreshResponse> RefreshAsync(HttpClient client, string? refreshToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/auth/refresh", UriKind.Relative));
        request.Headers.Add(AuthSchemes.RequestedWithHeader, AuthSchemes.RequestedWithValue);
        if (refreshToken is not null)
        {
            request.Headers.Add("Cookie", $"{AuthSchemes.RefreshCookie}={refreshToken}");
        }
        using var response = await client.SendAsync(request, Ct);
        var cookies = response.Headers.TryGetValues("Set-Cookie", out var values) ? values.ToList() : [];
        var body = response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<AccessTokenDto>(Ct) : null;
        return new RefreshResponse(response.StatusCode, body, cookies);
    }

    private static string NewRefreshToken(RefreshResponse response) =>
        response.SetCookies.Single().Split(';')[0][(AuthSchemes.RefreshCookie.Length + 1)..];

    private async Task<HttpStatusCode> MeStatusAsync(string accessToken, ApiFactory? app = null)
    {
        using var client = (app ?? factory).CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await client.GetAsync(new Uri("/api/me", UriKind.Relative), Ct);
        return response.StatusCode;
    }

    /// <summary>The return URL Google will send the browser back to, from the protected OAuth state.</summary>
    private static string? ReturnUrlInState(ApiFactory app, Uri location)
    {
        var state = System.Web.HttpUtility.ParseQueryString(location.Query)["state"];
        var options = app.Services.GetRequiredService<IOptionsMonitor<GoogleOptions>>().Get(AuthSchemes.Google);
        return options.StateDataFormat.Unprotect(state)?.RedirectUri;
    }
}
