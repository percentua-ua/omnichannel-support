using System.Text.RegularExpressions;

namespace SupportHub.Common.Helpers;

/// <summary>Masks personal data before text leaves the company (LLM and embedding providers).</summary>
public static partial class PiiMasker
{
    public static string Mask(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        text = EmailRegex().Replace(text, "[email]");
        text = IbanRegex().Replace(text, "[iban]");
        text = CardCandidateRegex().Replace(text, match => IsLuhnValid(match.Value) ? "[card]" : match.Value);
        text = InternationalPhoneRegex().Replace(text, "[phone]");
        return text;
    }

    /// <summary>
    /// An email for logs that still tells staff accounts apart (AUTH-007): the first two characters of the local part,
    /// then <c>***</c>, then the domain. Anything that is not an email becomes <c>[email]</c>.
    /// </summary>
    public static string MaskEmail(string? email)
    {
        var at = email?.LastIndexOf('@') ?? -1;
        if (email is null || at < 1 || at == email.Length - 1)
        {
            return "[email]";
        }
        return $"{email[..Math.Min(2, at)]}***{email[at..]}";
    }

    /// <summary>
    /// Replaces the value of every <c>access_token</c> query parameter (SignalR sends the bearer token that way on
    /// <c>/hubs/**</c>) with <c>***</c>, for URLs and query strings that reach logs or traces (AUTH-009).
    /// </summary>
    public static string MaskAccessTokens(string text) =>
        string.IsNullOrEmpty(text) || !text.Contains("access_token", StringComparison.OrdinalIgnoreCase)
            ? text
            : AccessTokenQueryRegex().Replace(text, "${name}***");

    private static bool IsLuhnValid(string candidate)
    {
        var digits = candidate.Where(char.IsAsciiDigit).Select(c => c - '0').ToArray();
        if (digits.Length is < 13 or > 19)
        {
            return false;
        }

        var sum = 0;
        for (var i = 0; i < digits.Length; i++)
        {
            var digit = digits[digits.Length - 1 - i];
            if (i % 2 == 1)
            {
                digit *= 2;
                if (digit > 9)
                {
                    digit -= 9;
                }
            }
            sum += digit;
        }
        return sum % 10 == 0;
    }

    [GeneratedRegex(@"(?<name>(?:^|[?&;\s])access_token=)[^&#\s""']*", RegexOptions.IgnoreCase)]
    private static partial Regex AccessTokenQueryRegex();

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}")]
    private static partial Regex EmailRegex();

    [GeneratedRegex(@"\b[A-Z]{2}\d{2}(?: ?[A-Z0-9]{4}){3,7}(?: ?[A-Z0-9]{1,4})?\b")]
    private static partial Regex IbanRegex();

    [GeneratedRegex(@"(?<!\d)(?:\d[ \-]?){12,18}\d(?!\d)")]
    private static partial Regex CardCandidateRegex();

    [GeneratedRegex(@"\+\d[\d \-()]{7,16}\d")]
    private static partial Regex InternationalPhoneRegex();
}
