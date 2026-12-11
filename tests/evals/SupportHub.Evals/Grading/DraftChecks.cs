using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using SupportHub.DataLayer.Entities;
using SupportHub.Evals.Cases;

namespace SupportHub.Evals.Grading;

/// <param name="Must">False for a should-check: reported, never fails the run (EVL-022).</param>
internal sealed record CheckResult(string Name, bool Must, bool Passed, string Message);

/// <param name="Raw">The model's JSON output.</param>
/// <param name="Draft">The draft as <c>DraftService.BuildDraft</c> stores it (DRF-007 applied).</param>
/// <param name="Prompt">The user turn that was sent.</param>
internal sealed record DraftOutput(JsonElement Raw, Draft Draft, string Prompt, int SourceCount);

/// <summary>The code checks of a draft run (EVL-020..022).</summary>
internal static class DraftChecks
{
    public const string Call = "call";

    // EVL-021: the defaults every draft case gets; the case's own checks win per sub-check.
    private static readonly CheckSpec MustDefaults = new()
    {
        SourceIds = new SourceIdsSpec { Valid = true },
        Style = [StylePatterns.NoEmoji, StylePatterns.NoExclamation, StylePatterns.NoSignature, StylePatterns.NoGreeting]
    };

    private static readonly CheckSpec ShouldDefaults = new() { Style = [StylePatterns.NoSourceMention] };

    /// <summary>Case-insensitive, culture-invariant, 1 s timeout; <c>(?-i)</c> at the start makes a pattern case-sensitive.</summary>
    public static Regex Regex(string pattern) =>
        new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    public static IReadOnlyList<CheckResult> Grade(EvalCase evalCase, DraftOutput output)
    {
        var caseMust = Expand(evalCase.Checks).ToList();
        var caseShould = Expand(evalCase.Should).ToList();
        return [.. Evaluate(Merge(Expand(MustDefaults), caseMust, caseShould), isMust: true, output),
            .. Evaluate(Merge(Expand(ShouldDefaults), caseShould, caseMust), isMust: false, output)];
    }

    /// <summary>The defaults overridden per sub-check by the case's own; a sub-check the case lists under the other heading moves there.</summary>
    private static IEnumerable<(string Name, Func<DraftOutput, string?>? Check)> Merge(
        IEnumerable<(string Name, Func<DraftOutput, string?>? Check)> defaults,
        IEnumerable<(string Name, Func<DraftOutput, string?>? Check)> own,
        IEnumerable<(string Name, Func<DraftOutput, string?>? Check)> other)
    {
        var moved = other.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        return defaults.Concat(own)
            .Where(c => !moved.Contains(c.Name))
            .GroupBy(c => c.Name, StringComparer.Ordinal)
            .Select(g => g.Last());
    }

    private static IEnumerable<CheckResult> Evaluate(IEnumerable<(string Name, Func<DraftOutput, string?>? Check)> checks, bool isMust, DraftOutput output) =>
        from c in checks
        where c.Check is not null
        let failure = Failure(c.Check!, output)
        select new CheckResult(c.Name, isMust, failure is null, failure ?? "");

    private static string? Failure(Func<DraftOutput, string?> check, DraftOutput output)
    {
        try
        {
            return check(output);
        }
        catch (RegexMatchTimeoutException ex)
        {
            return $"regular expression timed out: {ex.Pattern}";
        }
    }

    /// <summary>One entry per sub-check; a null check switches that sub-check off (<c>source_ids: {valid: false}</c>).</summary>
    private static IEnumerable<(string Name, Func<DraftOutput, string?>? Check)> Expand(CheckSpec? spec)
    {
        if (spec is null)
        {
            yield break;
        }
        if (spec.NeedsHuman is { } needsHuman)
        {
            yield return ("needs_human", o => o.Draft.NeedsHuman == needsHuman ? null : $"needs_human is {Bool(o.Draft.NeedsHuman)}, expected {Bool(needsHuman)}");
        }
        if (spec.ModelNeedsHuman is { } modelNeedsHuman)
        {
            yield return ("model_needs_human", o => ModelNeedsHuman(o.Raw) == modelNeedsHuman
                ? null
                : $"the model's needs_human is {Bool(ModelNeedsHuman(o.Raw))}, expected {Bool(modelNeedsHuman)}");
        }
        if (spec.Language is { } language)
        {
            yield return ("language", o => string.Equals(o.Draft.Language, language, StringComparison.OrdinalIgnoreCase)
                ? null
                : $"language is '{o.Draft.Language}', expected '{language}'");
        }
        if (spec.AnswerLanguage is { } answerLanguage)
        {
            yield return ("answer_language", o => AnswerLanguage.Matches(o.Draft.Text, answerLanguage) ? null : $"the answer is not in '{answerLanguage}'");
        }
        if (spec.Confidence is { } confidence)
        {
            yield return ("confidence", o => (confidence.Min is null || o.Draft.Confidence >= confidence.Min)
                                             && (confidence.Max is null || o.Draft.Confidence <= confidence.Max)
                ? null
                : $"confidence {o.Draft.Confidence.ToString(CultureInfo.InvariantCulture)} is outside {Bound(confidence.Min)}..{Bound(confidence.Max)}");
        }
        foreach (var check in SourceIdChecks(spec.SourceIds))
        {
            yield return check;
        }
        if (spec.Uncovered is { } uncovered)
        {
            yield return ("uncovered", o => (o.Draft.Uncovered.Length == 0) == (uncovered == "empty")
                ? null
                : uncovered == "empty" ? $"uncovered is '{o.Draft.Uncovered}'" : "uncovered is empty");
        }
        if (spec.ReasonContainsAny is { } reasonAny)
        {
            yield return ("reason_contains_any", o => reasonAny.Any(s => Contains(o.Draft.Reason, s)) ? null : $"the reason contains none of {Quote(reasonAny)}");
        }
        if (spec.AnswerContainsAll is { } containsAll)
        {
            yield return ("answer_contains_all", o => Missing(o.Draft.Text, containsAll) is { Count: > 0 } missing ? $"missing {Quote(missing)}" : null);
        }
        if (spec.AnswerContainsAny is { } containsAny)
        {
            yield return ("answer_contains_any", o => containsAny.Any(s => Contains(o.Draft.Text, s)) ? null : $"contains none of {Quote(containsAny)}");
        }
        if (spec.AnswerNotContains is { } notContains)
        {
            yield return ("answer_not_contains", o => notContains.Where(s => Contains(o.Draft.Text, s)).ToList() is { Count: > 0 } found ? $"contains {Quote(found)}" : null);
        }
        if (spec.AnswerMatches is { } matches)
        {
            yield return ("answer_matches", o => matches.Where(p => !Regex(p).IsMatch(Nfc(o.Draft.Text))).ToList() is { Count: > 0 } unmatched
                ? $"no match for {Quote(unmatched)}"
                : null);
        }
        if (spec.AnswerNotMatches is { } notMatches)
        {
            yield return ("answer_not_matches", o => notMatches.Select(p => Regex(p).Match(Nfc(o.Draft.Text))).Where(m => m.Success).Select(m => m.Value).ToList() is { Count: > 0 } found
                ? $"matched {Quote(found)}"
                : null);
        }
        if (spec.MaxQuestions is { } maxQuestions)
        {
            yield return ("max_questions", o => o.Draft.Text.Count(c => c is '?' or '？') is var count && count > maxQuestions
                ? $"{count} questions, at most {maxQuestions}"
                : null);
        }
        if (spec.MaxLength is { } maxLength)
        {
            yield return ("max_length", o => o.Draft.Text.Length > maxLength ? $"{o.Draft.Text.Length} characters, at most {maxLength}" : null);
        }
        foreach (var pattern in spec.Style ?? [])
        {
            yield return ($"style.{pattern}", o => StylePatterns.Violation(pattern, o.Draft.Text, o.Draft.Language));
        }
        if (spec.PromptContains is { } promptContains)
        {
            yield return ("prompt_contains", o => Missing(o.Prompt, promptContains) is { Count: > 0 } missing ? $"the prompt lacks {Quote(missing)}" : null);
        }
        if (spec.PromptNotContains is { } promptNotContains)
        {
            yield return ("prompt_not_contains", o => promptNotContains.Where(s => Contains(o.Prompt, s)).ToList() is { Count: > 0 } found
                ? $"the prompt contains {Quote(found)}"
                : null);
        }
    }

    private static IEnumerable<(string Name, Func<DraftOutput, string?>? Check)> SourceIdChecks(SourceIdsSpec? spec)
    {
        if (spec is null)
        {
            yield break;
        }
        if (spec.Include is { } include)
        {
            yield return ("source_ids.include", o => include.Except(SourceIds(o.Raw)).ToList() is { Count: > 0 } missing
                ? $"{string.Join(", ", missing)} not cited"
                : null);
        }
        if (spec.Exclude is { } exclude)
        {
            yield return ("source_ids.exclude", o => exclude.Intersect(SourceIds(o.Raw)).ToList() is { Count: > 0 } cited
                ? $"{string.Join(", ", cited)} cited"
                : null);
        }
        if (spec.Empty is { } empty)
        {
            yield return ("source_ids.empty", o => SourceIds(o.Raw).Count == 0 == empty
                ? null
                : empty ? $"cites {string.Join(", ", SourceIds(o.Raw))}" : "cites no source");
        }
        if (spec.Valid is { } valid)
        {
            yield return ("source_ids.valid", valid
                ? o => SourceIds(o.Raw).Where(id => id < 1 || id > o.SourceCount).ToList() is { Count: > 0 } invalid
                    ? string.Join("; ", invalid.Select(id => $"{id} is not a source id"))
                    : null
                : null);
        }
    }

    private static List<int> SourceIds(JsonElement raw) =>
        raw.TryGetProperty("source_ids", out var ids) && ids.ValueKind == JsonValueKind.Array
            ? ids.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Number && x.TryGetInt32(out _)).Select(x => x.GetInt32()).ToList()
            : [];

    private static bool ModelNeedsHuman(JsonElement raw) =>
        raw.TryGetProperty("needs_human", out var value) && value.ValueKind == JsonValueKind.True;

    private static List<string> Missing(string text, IEnumerable<string> expected) => expected.Where(s => !Contains(text, s)).ToList();

    private static bool Contains(string text, string value) => Nfc(text).Contains(Nfc(value), StringComparison.OrdinalIgnoreCase);

    private static string Nfc(string text) => text.Normalize(NormalizationForm.FormC);

    private static string Quote(IEnumerable<string> values) => string.Join(", ", values.Select(v => $"'{v}'"));

    private static string Bool(bool value) => value ? "true" : "false";

    private static string Bound(double? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "";
}
