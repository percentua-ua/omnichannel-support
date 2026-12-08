using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Http;
using SupportHub.Auth;

namespace SupportHub.ApiTests;

/// <summary>What happens when Google returns to <c>/signin-google</c> (the OAuth exchange itself is Google's).</summary>
public sealed class GoogleSignInTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Theory]
    [Trait("Req", "AUTH-003")]
    [InlineData("stranger@example.test", "true")]
    [InlineData(ApiFactory.PerfumeOperator, "false")]
    [InlineData(ApiFactory.PerfumeOperator, null)]
    public async Task Unknown_or_unverified_emails_get_no_session(string email, string? verified)
    {
        var context = TicketFor(email, verified, "/t/perfume/inbox");
        var tokensBefore = factory.Sessions.Tokens.Count;

        await GoogleSignIn.OnTicketReceived(context);

        Assert.True(context.Result?.Handled);
        Assert.Equal("/no-access", context.Response.Headers.Location.ToString());
        Assert.DoesNotContain(AuthSchemes.RefreshCookie, context.Response.Headers.SetCookie.ToString(), StringComparison.Ordinal);
        Assert.Equal(tokensBefore, factory.Sessions.Tokens.Count);
    }

    [Fact]
    [Trait("Req", "AUTH-003")]
    public async Task A_verified_configured_email_gets_a_refresh_cookie_and_returns_to_its_page()
    {
        var context = TicketFor("Operator@Example.test", "True", "/t/perfume/inbox");

        await GoogleSignIn.OnTicketReceived(context);

        Assert.True(context.Result?.Handled);
        Assert.Equal("/t/perfume/inbox", context.Response.Headers.Location.ToString());
        var cookie = context.Response.Headers.SetCookie.ToString();
        Assert.StartsWith($"{AuthSchemes.RefreshCookie}=", cookie, StringComparison.Ordinal);
        Assert.Contains("path=/auth", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
    }

    private TicketReceivedContext TicketFor(string email, string? verified, string returnUrl)
    {
        var http = new DefaultHttpContext { RequestServices = factory.Services };
        var claims = new List<Claim> { new(ClaimTypes.Email, email), new(ClaimTypes.Name, "Invented Name") };
        if (verified is not null)
        {
            claims.Add(new Claim(AuthSchemes.EmailVerifiedClaim, verified));
        }
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, AuthSchemes.Google));
        var scheme = new AuthenticationScheme(AuthSchemes.Google, null, typeof(GoogleHandler));
        var ticket = new AuthenticationTicket(principal, new AuthenticationProperties { RedirectUri = returnUrl }, AuthSchemes.Google);
        return new TicketReceivedContext(http, scheme, new GoogleOptions(), ticket) { ReturnUri = returnUrl };
    }
}
