using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SupportHub.Common.Enums;

namespace SupportHub.Auth;

public static class AuthenticationSetup
{
    /// <summary>Bearer tokens backed by the session store, Google (only when configured, AUTH-002) and the policies.</summary>
    public static IServiceCollection AddSupportHubAuth(this IServiceCollection services, AuthSettings settings)
    {
        services.AddSingleton(settings);
        services.AddSingleton<SessionService>();
        services.AddSingleton<SessionRevocationSignal>();
        services.AddSingleton<IAuthorizationHandler, AccessHandler>();
        services.AddHostedService<AuthStoreStartup>();

        var authentication = services.AddAuthentication(AuthSchemes.Bearer)
            .AddScheme<BearerTokenOptions, BearerTokenHandler>(AuthSchemes.Bearer, options =>
                options.ServiceToken = settings.Options.ServiceToken.Trim());

        var clientId = settings.Options.Google.ClientId;
        var clientSecret = settings.Options.Google.ClientSecret;
        if (!string.IsNullOrWhiteSpace(clientId) && !string.IsNullOrWhiteSpace(clientSecret))
        {
            authentication.AddGoogle(AuthSchemes.Google, options =>
            {
                options.ClientId = clientId;
                options.ClientSecret = clientSecret;
                options.CallbackPath = "/signin-google";
                options.ClaimActions.MapJsonKey(AuthSchemes.EmailVerifiedClaim, "email_verified");
                // Google redirects back with a top-level GET, which carries Lax cookies; None would need HTTPS.
                options.CorrelationCookie.SameSite = SameSiteMode.Lax;
                options.CorrelationCookie.SecurePolicy = Microsoft.AspNetCore.Http.CookieSecurePolicy.SameAsRequest;
                options.Events.OnTicketReceived = GoogleSignIn.OnTicketReceived;
                options.Events.OnRemoteFailure = GoogleSignIn.OnRemoteFailure;
            });
        }

        var signedIn = new AuthorizationPolicyBuilder(AuthSchemes.Bearer).RequireAuthenticatedUser().AddRequirements(new SignedInRequirement()).Build();
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(signedIn)
            .AddPolicy(AuthPolicies.SignedIn, signedIn)
            .AddPolicy(AuthPolicies.TenantOperator, policy =>
                policy.RequireAuthenticatedUser().AddRequirements(new TenantRoleRequirement(TenantRole.Operator)))
            .AddPolicy(AuthPolicies.TenantAdmin, policy =>
                policy.RequireAuthenticatedUser().AddRequirements(new TenantRoleRequirement(TenantRole.TenantAdmin)))
            .AddPolicy(AuthPolicies.SuperAdmin, policy => policy.RequireAuthenticatedUser().AddRequirements(new SuperAdminRequirement()));
        return services;
    }

    /// <summary>The controllers of this assembly (<c>/auth/*</c>, <c>/api/me</c>, <c>/api/auth/sessions</c>).</summary>
    public static IMvcBuilder AddSupportHubAuthControllers(this IMvcBuilder mvc) => mvc.AddApplicationPart(typeof(AuthController).Assembly);

    /// <summary>After routing and tenant resolution.</summary>
    public static IApplicationBuilder UseSupportHubAuth(this IApplicationBuilder app)
    {
        var services = app.ApplicationServices;
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(AuthenticationSetup));
        var schemes = services.GetRequiredService<IAuthenticationSchemeProvider>();
        if (schemes.GetSchemeAsync(AuthSchemes.Google).GetAwaiter().GetResult() is null)
        {
            logger.LogWarning("Auth:Google:ClientId / Auth:Google:ClientSecret are not set; Google sign-in is disabled and nobody can sign in");
        }
        if (services.GetRequiredService<AuthSettings>().UserCount == 0)
        {
            logger.LogWarning("No users in Auth:SuperAdmins / Auth:Users; nobody can sign in");
        }
        return app.UseAuthentication().UseAuthorization();
    }
}
