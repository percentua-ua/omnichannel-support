namespace SupportHub.Common.Extensions;

public static class StringExtensions
{
    /// <summary>The first <paramref name="maxLength"/> characters of <paramref name="text"/>, or all of it when shorter.</summary>
    public static string Truncate(this string text, int maxLength) =>
        text.Length <= maxLength ? text : text[..maxLength];

    /// <summary>Base URLs need the slash, or relative request paths replace their last segment.</summary>
    public static string WithTrailingSlash(this string url) => url.EndsWith('/') ? url : url + "/";
}
