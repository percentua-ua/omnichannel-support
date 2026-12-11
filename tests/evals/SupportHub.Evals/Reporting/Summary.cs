using System.Text.Json;
using System.Text.Json.Serialization;
using SupportHub.Evals.Cases;
using SupportHub.Evals.Running;

namespace SupportHub.Evals.Reporting;

/// <summary><c>summary.json</c>, and the shape of <c>baseline.json</c> (EVL-030, EVL-031, EVL-035, EVL-041).</summary>
internal sealed record EvalSummary(
    int Schema,
    DateTimeOffset CreatedAt,
    string Commit,
    string Label,
    string Stage,
    VariantInfo Variant,
    int RunsPerCase,
    SuiteSummary Suite,
    SortedDictionary<string, CaseSummary> Cases);

/// <param name="SystemHash">Hash of the system blocks per tenant.</param>
internal sealed record VariantInfo(string? Prompts, string? PromptsHash, string Model, string FastModel, SortedDictionary<string, string> SystemHash)
{
    // The judge model when the run was judged (--judge, EVL-060); null otherwise.
    public string? JudgeModel { get; init; }
}

internal sealed record TokenTotals(long Input, long Output, long CacheRead, long CacheWrite)
{
    [JsonIgnore]
    public long Total => Input + Output + CacheRead + CacheWrite;
}

internal sealed record LatencySummary(long P50, long P95);

/// <param name="CriticalPassRate">Mean pass rate of the critical cases; null without critical cases.</param>
/// <param name="NotRun">Runs not started because the budget was reached (EVL-050).</param>
internal sealed record SuiteSummary(
    int Cases,
    double PassRate,
    double? CriticalPassRate,
    int CasesAtOne,
    int NotRun,
    TokenTotals Tokens,
    double CostUsd,
    double CostPerRunUsd,
    LatencySummary LatencyMs)
{
    // Cost of the judge calls (EVL-060), apart from CostUsd so a judged run compares with an unjudged baseline.
    public double JudgeCostUsd { get; init; }
}

/// <param name="Status"><c>regressed</c>, <c>improved</c>, <c>new</c> or <c>unchanged</c> against the baseline (EVL-033).</param>
/// <param name="Checks">Pass rate of each must check over the runs that graded it.</param>
internal sealed record CaseSummary(
    bool Critical,
    double PassRate,
    string Status,
    SortedDictionary<string, double> Checks,
    SortedDictionary<string, double> Should,
    TokenTotals Tokens,
    double CostUsd,
    double CostPerRunUsd,
    LatencySummary LatencyMs);

internal static class Summary
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    // Relaxed escaping keeps Cyrillic text and quotes readable in runs/review/labels .jsonl, which people read and edit.
    // The files are only written to disk, never embedded in HTML, so the stricter default buys nothing here.
    public static readonly JsonSerializerOptions JsonLines =
        new(JsonSerializerDefaults.Web) { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static EvalSummary Build(
        IReadOnlyList<EvalCase> cases, IReadOnlyList<RunRecord> runs, int runsPerCase, DateTimeOffset createdAt, string commit, string label,
        VariantInfo variant)
    {
        var caseSummaries = new SortedDictionary<string, CaseSummary>(StringComparer.Ordinal);
        foreach (var evalCase in cases)
        {
            var caseRuns = runs.Where(r => r.CaseId == evalCase.Id).ToList();
            caseSummaries[evalCase.Id] = new CaseSummary(
                evalCase.Critical,
                Rate(caseRuns.Count(r => r.Status == RunRecord.Passed), runsPerCase),
                BaselineDiff.New,
                CheckRates(caseRuns, must: true),
                CheckRates(caseRuns, must: false),
                Tokens(caseRuns),
                Cost(caseRuns),
                CostPerRun(caseRuns),
                Latency(caseRuns));
        }

        var critical = caseSummaries.Values.Where(c => c.Critical).ToList();
        var suite = new SuiteSummary(
            caseSummaries.Count,
            Mean(caseSummaries.Values.Select(c => c.PassRate)),
            critical.Count == 0 ? null : Mean(critical.Select(c => c.PassRate)),
            caseSummaries.Values.Count(c => c.PassRate >= 1.0),
            runs.Count(r => r.Status == RunRecord.NotRun),
            Tokens(runs),
            Cost(runs),
            CostPerRun(runs),
            Latency(runs))
        {
            JudgeCostUsd = Math.Round(runs.Sum(r => r.Judge?.CostUsd ?? 0), 6)
        };
        return new EvalSummary(1, createdAt, commit, label, EvalCaseLoader.DraftStage, variant, runsPerCase, suite, caseSummaries);
    }

    public static EvalSummary? ReadOrNull(string file) =>
        File.Exists(file) ? JsonSerializer.Deserialize<EvalSummary>(File.ReadAllText(file), Json) : null;

    public static void Write(string file, EvalSummary summary) => File.WriteAllText(file, JsonSerializer.Serialize(summary, Json) + "\n");

    public static double Rate(int passed, int total) => total == 0 ? 0 : Math.Round((double)passed / total, 2);

    private static SortedDictionary<string, double> CheckRates(List<RunRecord> runs, bool must) =>
        new(runs.SelectMany(r => r.Checks).Where(c => c.Must == must)
            .GroupBy(c => c.Name)
            .ToDictionary(g => g.Key, g => Rate(g.Count(c => c.Passed), g.Count())), StringComparer.Ordinal);

    private static TokenTotals Tokens(IEnumerable<RunRecord> runs)
    {
        var usages = runs.Where(r => r.Usage is not null).Select(r => r.Usage!).ToList();
        return new TokenTotals(
            usages.Sum(u => (long)u.InputTokens), usages.Sum(u => (long)u.OutputTokens),
            usages.Sum(u => (long)u.CacheReadTokens), usages.Sum(u => (long)u.CacheWriteTokens));
    }

    private static double Cost(IEnumerable<RunRecord> runs) => Math.Round(runs.Sum(r => r.CostUsd), 6);

    /// <summary>Mean cost of the calls that were made.</summary>
    private static double CostPerRun(IReadOnlyCollection<RunRecord> runs)
    {
        var made = runs.Where(r => r.Status != RunRecord.NotRun).ToList();
        return made.Count == 0 ? 0 : Math.Round(made.Sum(r => r.CostUsd) / made.Count, 6);
    }

    private static LatencySummary Latency(IEnumerable<RunRecord> runs)
    {
        var sorted = runs.Where(r => r.LatencyMs is not null).Select(r => r.LatencyMs!.Value).Order().ToList();
        return new LatencySummary(Percentile(sorted, 0.50), Percentile(sorted, 0.95));
    }

    /// <summary>Nearest rank.</summary>
    private static long Percentile(List<long> sorted, double p) =>
        sorted.Count == 0 ? 0 : sorted[Math.Max(0, (int)Math.Ceiling(p * sorted.Count) - 1)];

    private static double Mean(IEnumerable<double> values)
    {
        var list = values.ToList();
        return list.Count == 0 ? 0 : Math.Round(list.Average(), 2);
    }
}
