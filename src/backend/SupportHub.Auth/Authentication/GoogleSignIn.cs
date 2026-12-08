using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SupportHub.Common.Helpers;

namespace SupportHub.Auth;

/// <summary>Decides who gets a session after Google answers (AUTH-003) and logs it (AUTH-009).</summary>
internal static class GoogleSignIn
{
    public const string NoAccessPath = "/no-access";
    public const string SignInFailedPath = "/login?error=sign-in-failed";

    public static async Task OnTicketReceived(TicketReceivedContext context)
    {
        var services = context.HttpContext.RequestServices;
        var settings = services.GetRequiredService<AuthSettings>();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(GoogleSignIn));

        var email = context.Principal?.FindFirstValue(ClaimTypes.Email)?.Trim();
        var verified = string.Equals(context.Principal?.FindFirstValue(AuthSchemes.EmailVerifiedClaim), "true", StringComparison.OrdinalIgnoreCase);
        var denial = string.IsNullOrEmpty(email) ? "Google returned no email"
            : !verified ? "the Google email is not verified"
            : settings.Find(email) is null ? "the email is not a configured user"
            : null;
        // No cookie sign-in ever happens: the session is ours, the Google ticket is dropped here.
        context.HandleResponse();
        if (denial is not null)
        {
            logger.LogWarning("Sign-in denied for {Email}: {Reason}", PiiMasker.MaskEmail(email), denial);
            // AUTH-003: no personal data in the URL (it would end up in browser history and access logs).
            context.Response.Redirect(NoAccessPath);
            return;
        }

        var name = context.Principal?.FindFirstValue(ClaimTypes.Name);
        var tokens = await services.GetRequiredService<SessionService>().StartAsync(
            email!, string.IsNullOrWhiteSpace(name) ? email! : name, context.Request.Headers.UserAgent.ToString(), context.HttpContext.RequestAborted);
        RefreshCookie.Set(context.HttpContext, tokens.RefreshToken!, tokens.RefreshExpiresAt);
        logger.LogInformation("Sign-in of {Email}", PiiMasker.MaskEmail(email));
        context.Response.Redirect(ReturnUrls.Local(context.ReturnUri));
    }

    public static Task OnRemoteFailure(RemoteFailureContext context)
    {
        var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(GoogleSignIn));
        logger.LogWarning("Google sign-in failed: {Error}", context.Failure?.Message);
        context.Response.Redirect(SignInFailedPath);
        context.HandleResponse();
        return Task.CompletedTask;
    }
}
