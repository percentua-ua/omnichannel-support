using System.Text;
using System.Text.RegularExpressions;

namespace SupportHub.Evals.Grading;

/// <summary>The named <c>style</c> patterns of EVL-020 (design: "Named style patterns"); one place to tune them.</summary>
internal static partial class StylePatterns
{
    public const string NoEmoji = "no_emoji";
    public const string NoExclamation = "no_exclamation";
    public const string NoGreeting = "no_greeting";
    public const string NoSignature = "no_signature";
    public const string NoSourceMention = "no_source_mention";
    public const string FormalAddress = "formal_address";

    public static readonly IReadOnlyList<string> Names = [NoEmoji, NoExclamation, NoGreeting, NoSignature, NoSourceMention, FormalAddress];

    /// <param name="language">The model's <c>language</c>; picks the word list of <see cref="FormalAddress"/>.</param>
    /// <returns>Null when the answer keeps the pattern, otherwise what broke it.</returns>
    public static string? Violation(string pattern, string answer, string language) => pattern switch
    {
        NoEmoji => answer.EnumerateRunes().FirstOrDefault(IsEmoji) is { Value: > 0 } emoji ? $"emoji '{emoji}'" : null,
        NoExclamation => answer.IndexOfAny(['!', '¡']) >= 0 ? "exclamation mark" : null,
        NoGreeting => Greeting().Match(answer.TrimStart()) is { Success: true } m ? $"greeting '{m.Value}'" : null,
        NoSignature => LastLines(answer).Select(line => Signature().Match(line)).FirstOrDefault(m => m.Success) is { } m ? $"signature '{m.Value}'" : null,
        NoSourceMention => SourceMention().Match(answer) is { Success: true } m ? $"mentions '{m.Value}'" : null,
        FormalAddress => InformalAddress(language)?.Match(answer) is { Success: true } m ? $"informal '{m.Value}'" : null,
        _ => throw new ArgumentOutOfRangeException(nameof(pattern), pattern, "Unknown style pattern")
    };

    private static bool IsEmoji(Rune rune) =>
        rune.Value is (>= 0x1F000 and <= 0x1FAFF) or (>= 0x2600 and <= 0x27BF) or 0xFE0F;

    // The last line, and the one before it for a sign-off followed by a name ("Best regards,\nAnna").
    private static IEnumerable<string> LastLines(string answer) =>
        answer.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).TakeLast(2);

    // Email-style or informal openings only; neutral chat greetings (hello, good afternoon, добрий день, вітаю,
    // здравствуйте…) pass (AST-021, spec Decisions 7).
    [GeneratedRegex(@"^(dear|hi|hey|шановн\w*|уважаем\w*|привіт|привет)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Greeting();

    // Sign-off words start a line; "your … team" and "(ваша) команда …" (uk and ru) only as a whole short line, so
    // "Your support team will call you" or "Команда підтримки зв'яжеться з вами" is not a signature.
    [GeneratedRegex(@"^(((best|kind|warm)\s+regards|regards|sincerely|cheers|з повагою|с уважением)\b|your\s+(\S+\s+){0,3}team[.,]?$|(ваша\s+)?команда(\s+\S+){0,3}[.,]?$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Signature();

    [GeneratedRegex(@"\bsources?\b|\bdocuments?\b|джерел|источник", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SourceMention();

    // Informal "you" as a whole word: the Ukrainian list for uk answers, the Russian one for ru; other languages pass.
    private static Regex? InformalAddress(string language) => language.ToLowerInvariant() switch
    {
        "uk" => UkrainianInformal(),
        "ru" => RussianInformal(),
        _ => null
    };

    [GeneratedRegex(@"(?<!\p{L})(ти|тебе|тобі|тобою|твій|твоя|твоє|твої|твого|твоєї)(?!\p{L})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UkrainianInformal();

    [GeneratedRegex(@"(?<!\p{L})(ты|тебя|тебе|тобой|твой|твоя|твоё|твое|твои|твоего|твоей)(?!\p{L})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RussianInformal();
}
