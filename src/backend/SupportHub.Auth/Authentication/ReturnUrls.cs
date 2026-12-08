namespace SupportHub.Auth;

internal static class ReturnUrls
{
    /// <summary>
    /// <paramref name="returnUrl"/> when it is a path on this site, otherwise <c>/</c> (AUTH-001): no scheme, no
    /// protocol-relative <c>//host</c> or <c>/\host</c>, no control characters.
    /// </summary>
    public static string Local(string? returnUrl)
    {
        if (string.IsNullOrEmpty(returnUrl) || returnUrl[0] != '/' || returnUrl.Any(char.IsControl))
        {
            return "/";
        }
        if (returnUrl.Length > 1 && returnUrl[1] is '/' or '\\')
        {
            return "/";
        }
        return returnUrl;
    }
}
