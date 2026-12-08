using Microsoft.AspNetCore.Http;

namespace SupportHub.Auth;

/// <summary>The refresh token travels only in this cookie, never in a body or URL (AUTH-005).</summary>
internal static class RefreshCookie
{
    public static string? Read(HttpRequest request) => request.Cookies[AuthSchemes.RefreshCookie];

    public static void Set(HttpContext http, string refreshToken, DateTime expiresAt) =>
        http.Response.Cookies.Append(AuthSchemes.RefreshCookie, refreshToken, Options(http, expiresAt));

    public static void Clear(HttpContext http) =>
        http.Response.Cookies.Delete(AuthSchemes.RefreshCookie, Options(http, null));

    private static CookieOptions Options(HttpContext http, DateTime? expiresAt) => new()
    {
        HttpOnly = true,
        Path = AuthSchemes.RefreshCookiePath,
        SameSite = SameSiteMode.Strict,
        Secure = http.Request.IsHttps,
        Expires = expiresAt is { } expires ? new DateTimeOffset(expires, TimeSpan.Zero) : null
    };
}
