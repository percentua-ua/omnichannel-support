using System.Globalization;
using System.Text.RegularExpressions;
using SupportHub.Evals.Grading;
using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace SupportHub.Evals.Cases;

internal sealed record CaseLoadResult(IReadOnlyList<EvalCase> Cases, IReadOnlyList<string> Errors);

/// <summary>Reads and validates <c>test-cases/eval-cases/&lt;stage&gt;/*.yaml</c> and <c>golden/*.yaml</c> (EVL-010..015).</summary>
internal static partial class EvalCaseLoader
{
    public const string DraftStage = "draft";
    public const string GoldenFolder = "golden";
    public static readonly IReadOnlyList<string> Stages = [DraftStage, "query_rewrite", "retrieval", "image"];
    public static readonly IReadOnlyList<string> Tenants = ["default", "perfume", "bags"];

    private static readonly IDeserializer Yaml = new DeserializerBuilder()
        .WithNamingConvention(UnderscoredNamingConvention.Instance)
        .Build();

    /// <summary>Every case in the stage folders below <paramref name="casesRoot"/>; files directly in it (e.g. the rubric) are not cases.</summary>
    public static CaseLoadResult LoadAll(string casesRoot, string repositoryRoot)
    {
        var errors = new List<string>();
        var cases = Directory.EnumerateDirectories(casesRoot).Order(StringComparer.Ordinal)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.yaml").Order(StringComparer.Ordinal))
            .Select(file => Load(file, repositoryRoot, errors))
            .OfType<EvalCase>()
            .ToList();
        errors.AddRange(cases.GroupBy(c => c.Id, StringComparer.Ordinal).Where(g => g.Count() > 1)
            .Select(g => $"Case id '{g.Key}' is used by {string.Join(" and ", g.Select(c => c.File))}"));

        // Judge items name rubric criteria (EVL-060); the rubric is needed only when a case has any.
        if (cases.Any(c => c.Judge.Count > 0) && JudgeRubric.Load(Path.Combine(casesRoot, JudgeRubric.FileName), errors) is { } rubric)
        {
            errors.AddRange(cases.SelectMany(c => c.Judge.Where(item => item.Rubric.Length > 0 && rubric.Find(item.Rubric) is null)
                .Select(item => $"{c.File}: judge: '{item.Rubric}' is not a criterion of {JudgeRubric.FileName}")));
        }
        return new CaseLoadResult(cases, errors);
    }

    /// <returns>The case, or null with the problems added to <paramref name="errors"/> as "file: problem".</returns>
    public static EvalCase? Load(string path, string repositoryRoot, List<string> errors)
    {
        var display = Path.GetRelativePath(repositoryRoot, path).Replace('\\', '/');
        EvalCase? evalCase;
        try
        {
            evalCase = Yaml.Deserialize<EvalCase?>(File.ReadAllText(path));
        }
        catch (YamlException ex)
        {
            errors.Add($"{display}: {ex.Message}{(ex.InnerException is null ? "" : $" {ex.InnerException.Message}")}");
            return null;
        }
        if (evalCase is null)
        {
            errors.Add($"{display}: the file is empty");
            return null;
        }

        evalCase.File = display;
        var folder = Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(path)))!;
        var problems = Problems(evalCase, folder, Path.GetFileNameWithoutExtension(path), repositoryRoot).ToList();
        errors.AddRange(problems.Select(p => $"{display}: {p}"));
        return problems.Count == 0 ? evalCase : null;
    }

    /// <summary>The cases of <paramref name="stage"/> (golden cases have stage <c>draft</c>), narrowed by id pattern and tag (EVL-052).</summary>
    public static List<EvalCase> Select(IEnumerable<EvalCase> cases, string stage, string? idPattern, string? tag)
    {
        var idRegex = idPattern is null ? null : new Regex("^" + Regex.Escape(idPattern).Replace("\\*", ".*", StringComparison.Ordinal) + "$", RegexOptions.CultureInvariant);
        return cases.Where(c => c.Stage == stage
                                && (idRegex is null || idRegex.IsMatch(c.Id))
                                && (tag is null || c.Tags.Contains(tag, StringComparer.Ordinal)))
            .ToList();
    }

    private static IEnumerable<string> Problems(EvalCase c, string folder, string fileName, string repositoryRoot) =>
        Failed(
                (c.Schema != 1, "schema must be 1"),
                (c.Id != fileName, $"id '{c.Id}' differs from the file name '{fileName}'"),
                (!Stages.Contains(c.Stage), $"stage '{c.Stage}' must be one of {string.Join(", ", Stages)}"),
                (Stages.Contains(c.Stage) && (folder == GoldenFolder ? c.Stage != DraftStage : folder != c.Stage),
                    $"stage '{c.Stage}' doesn't belong in the folder '{folder}'"),
                (string.IsNullOrWhiteSpace(c.Title), "title is missing"),
                (c.Reqs.Count == 0, "reqs is missing"),
                (!Tenants.Contains(c.Tenant), $"tenant '{c.Tenant}' must be one of {string.Join(", ", Tenants)}"))
            .Concat(GoldenProblems(c.Golden, folder == GoldenFolder, repositoryRoot))
            .Concat(c.Input is null ? ["input is missing"] : c.Stage == DraftStage ? DraftInputProblems(c.Input) : [])
            .Concat(JudgeProblems(c))
            .Concat(ControlCharacters.Find(c))
            .Concat(Failed((c.Checks is null, "checks is missing")))
            .Concat(CheckProblems("checks", c.Checks))
            .Concat(CheckProblems("should", c.Should));

    /// <summary>The messages of the rules that failed, in order.</summary>
    private static IEnumerable<string> Failed(params (bool Failed, string Message)[] rules) =>
        rules.Where(r => r.Failed).Select(r => r.Message);

    private static IEnumerable<string> GoldenProblems(GoldenSpec? golden, bool inGoldenFolder, string repositoryRoot) => (golden, inGoldenFolder) switch
    {
        (null, true) => ["golden is missing (required for a case in golden/)"],
        (null, false) => [],
        (not null, false) => ["golden is only allowed for a case in golden/"],
        ({ } g, true) => Failed(
                (!GoldenId().IsMatch(g.Tc), $"golden.tc '{g.Tc}' is not a TC-GLD-NNN id"),
                (string.IsNullOrWhiteSpace(g.Answer), "golden.answer is missing"),
                (g.Uploads is null, "golden.uploads is missing (use [] for none)"))
            .Concat((g.Uploads ?? []).Where(u => !File.Exists(Path.Combine(repositoryRoot, u))).Select(u => $"golden.uploads: '{u}' doesn't exist"))
    };

    private static IEnumerable<string> JudgeProblems(EvalCase c) =>
        c.Judge.Select((j, i) => (j, i))
            .Where(x => string.IsNullOrWhiteSpace(x.j.Rubric) || string.IsNullOrWhiteSpace(x.j.Expect))
            .Select(x => $"judge[{x.i}] needs a rubric and an expect")
            .Concat(c.Judge.GroupBy(j => j.Rubric, StringComparer.Ordinal).Where(g => g.Count() > 1)
                .Select(g => $"judge: '{g.Key}' is listed more than once"))
            // EVL-066: the criterion compares with golden.answer, which only golden cases have.
            .Concat(Failed((c.Golden is null && c.Judge.Any(j => j.Rubric == JudgeRubric.MatchesGolden),
                $"judge: {JudgeRubric.MatchesGolden} is only allowed in a golden case (one with a golden field, in golden/)")));

    private static IEnumerable<string> DraftInputProblems(CaseInput input)
    {
        var conversation = input.Conversation ?? [];
        return Failed(
                (conversation.Count == 0, "input.conversation is missing"),
                (input.Sources is null, "input.sources is missing (use [] for none)"),
                (input.ExchangeRates is null, "input.exchange_rates is missing (use [] for none)"))
            .Concat(conversation.SelectMany((item, i) => Failed(
                ((item.Customer is null) == (item.Support is null), $"input.conversation[{i}] needs exactly one of customer and support"),
                (item.Support is not null && item.Attachments.Count > 0, $"input.conversation[{i}]: only customer messages may have attachments"),
                (item.Attachments.Any(a => string.IsNullOrWhiteSpace(a.Type)), $"input.conversation[{i}].attachments: type is missing"))))
            .Concat((input.Sources ?? []).Select((s, i) => (s, i))
                .Where(x => string.IsNullOrWhiteSpace(x.s.Title) || string.IsNullOrWhiteSpace(x.s.Text))
                .Select(x => $"input.sources[{x.i}] needs a title and a text"))
            .Concat((input.ExchangeRates ?? []).Where(r => !IsValid(r))
                .Select(r => $"input.exchange_rates: '{r.Currency}' needs a currency, a positive uah_per_unit and a date yyyy-MM-dd"));
    }

    private static bool IsValid(RateItem rate) =>
        !string.IsNullOrWhiteSpace(rate.Currency) && rate.UahPerUnit > 0
        && DateOnly.TryParseExact(rate.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    private static IEnumerable<string> CheckProblems(string key, CheckSpec? spec) => spec is null
        ? []
        : Failed(
                (spec.AnswerLanguage is not null && !AnswerLanguage.Codes.Contains(spec.AnswerLanguage),
                    $"{key}.answer_language '{spec.AnswerLanguage}' must be one of {string.Join(", ", AnswerLanguage.Codes)}"),
                (spec.Uncovered is not null and not ("empty" or "non_empty"), $"{key}.uncovered '{spec.Uncovered}' must be empty or non_empty"))
            .Concat((spec.Style ?? []).Where(s => !StylePatterns.Names.Contains(s)).Select(s => $"{key}.style: unknown pattern '{s}'"))
            .Concat((spec.AnswerMatches ?? []).Concat(spec.AnswerNotMatches ?? [])
                .Select(p => (Pattern: p, Error: RegexError(p)))
                .Where(x => x.Error is not null)
                .Select(x => $"{key}: invalid regular expression '{x.Pattern}': {x.Error}"));

    private static string? RegexError(string pattern)
    {
        try
        {
            _ = DraftChecks.Regex(pattern);
            return null;
        }
        catch (ArgumentException ex)
        {
            return ex.Message;
        }
    }

    [GeneratedRegex(@"^TC-GLD-\d{3}$")]
    private static partial Regex GoldenId();
}
