namespace SupportHub.Evals.Grading;

/// <summary>
/// Script heuristic for the language of an answer (design: checks): <c>en</c> has no Cyrillic letter, <c>uk</c> has
/// one of і ї є ґ and none of ы э ё ъ, <c>ru</c> the other way round.
/// </summary>
internal static class AnswerLanguage
{
    public static readonly IReadOnlyList<string> Codes = ["en", "uk", "ru"];

    private const string UkrainianOnly = "іїєґ";
    private const string RussianOnly = "ыэёъ";

    public static bool Matches(string answer, string code)
    {
        var text = answer.ToLowerInvariant();
        var ukrainian = text.AsSpan().IndexOfAny(UkrainianOnly) >= 0;
        var russian = text.AsSpan().IndexOfAny(RussianOnly) >= 0;
        return code switch
        {
            "en" => !text.Any(IsCyrillic),
            "uk" => ukrainian && !russian,
            "ru" => russian && !ukrainian,
            _ => false
        };
    }

    private static bool IsCyrillic(char c) => c is >= '\u0400' and <= '\u04FF';
}
