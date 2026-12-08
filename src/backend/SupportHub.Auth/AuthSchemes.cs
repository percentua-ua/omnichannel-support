using Microsoft.AspNetCore.Authentication.Google;

namespace SupportHub.Auth;

public static class AuthSchemes
{
    /// <summary>The only scheme the API authenticates with: <c>Authorization: Bearer</c> (access token or service token).</summary>
    public const string Bearer = "Bearer";

    public const string Google = GoogleDefaults.AuthenticationScheme;

    /// <summary>HttpOnly, <c>Path=/auth</c>, <c>SameSite=Strict</c>; the only place the refresh token is sent (AUTH-005).</summary>
    public const string RefreshCookie = "SupportHub.Refresh";

    public const string RefreshCookiePath = "/auth";

    /// <summary>Required on <c>/auth/refresh</c> and <c>/auth/logout</c> (AUTH-025); a cross-site form cannot send it.</summary>
    public const string RequestedWithHeader = "X-Requested-With";

    public const string RequestedWithValue = "SupportHub";

    /// <summary>SignalR's WebSocket / SSE transports cannot send headers; accepted on <c>/hubs/**</c> only.</summary>
    public const string HubTokenQuery = "access_token";

    /// <summary>Claim of the service-token principal (AUTH-026).</summary>
    public const string ServiceClaim = "supporthub:service";

    public const string SessionClaim = "supporthub:session";

    public const string EmailVerifiedClaim = "email_verified";
}
