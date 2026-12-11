using System.Globalization;

namespace SupportHub.Evals.Reporting;

/// <summary>Compares a summary with the baseline (EVL-033) and derives the exit code (EVL-034).</summary>
internal static class BaselineDiff
{
    public const string Regressed = "regressed";
    public const string Improved = "improved";
    public const string New = "new";
    public const string Unchanged = "unchanged";

    public const int Passed = 0;
    public const int QualityFailure = 1;
    public const int NotCompleted = 2;

    public static EvalSummary Apply(EvalSummary summary, EvalSummary? baseline, double tolerance)
    {
        var cases = new SortedDictionary<string, CaseSummary>(StringComparer.Ordinal);
        foreach (var (id, current) in summary.Cases)
        {
            var before = baseline?.Cases.GetValueOrDefault(id);
            cases[id] = current with { Status = Status(current.PassRate, before?.PassRate, tolerance) };
        }
        return summary with { Cases = cases };
    }

    public static string Status(double passRate, double? baselinePassRate, double tolerance)
    {
        if (baselinePassRate is not { } before)
        {
            return New;
        }
        var change = Math.Round(passRate - before, 4);
        return change < -tolerance ? Regressed : change > tolerance ? Improved : Unchanged;
    }

    /// <param name="complete">False when runs were not started (budget reached).</param>
    public static int ExitCode(EvalSummary summary, bool complete) =>
        !complete ? NotCompleted
        : summary.Cases.Values.Any(c => c.Status == Regressed || (c.Critical && c.PassRate < 1.0)) ? QualityFailure
        : Passed;

    /// <summary>Suite pass rate, total tokens, cost per run and p95 latency, with the change against the baseline.</summary>
    public static IReadOnlyList<string> SuiteChanges(EvalSummary summary, EvalSummary? baseline)
    {
        var suite = summary.Suite;
        var before = baseline?.Suite;
        return
        [
            Line("pass rate", suite.PassRate, before?.PassRate, "0.00"),
            Line("tokens", suite.Tokens.Total, before?.Tokens.Total, "0"),
            Line("cost per run (USD)", suite.CostPerRunUsd, before?.CostPerRunUsd, "0.0000"),
            Line("p95 latency (ms)", suite.LatencyMs.P95, before?.LatencyMs.P95, "0")
        ];
    }

    private static string Line(string name, double value, double? before, string format) =>
        before is { } b
            ? $"{name}: {Format(value, format)} (baseline {Format(b, format)}, {(value - b >= 0 ? "+" : "")}{Format(value - b, format)})"
            : $"{name}: {Format(value, format)} (no baseline)";

    private static string Format(double value, string format) => value.ToString(format, CultureInfo.InvariantCulture);
}
