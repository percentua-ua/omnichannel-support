using System.Globalization;
using System.Text;
using SupportHub.Evals.Grading;
using SupportHub.Evals.Running;

namespace SupportHub.Evals.Reporting;

/// <summary><c>summary.md</c>: the report for people (design: Report).</summary>
internal static class MarkdownReport
{
    /// <param name="judgeStatus">Where the judge's trust comes from (<see cref="JudgeTrust.Status"/>); null when the run was not judged.</param>
    public static string Render(EvalSummary summary, EvalSummary? baseline, IReadOnlyList<RunRecord> runs, int exitCode, string? judgeStatus = null)
    {
        var text = new StringBuilder();
        var variant = summary.Variant;
        text.Append(CultureInfo.InvariantCulture, $"# Eval run {summary.CreatedAt:yyyy-MM-dd HH:mm}{(summary.Label.Length > 0 ? $" - {summary.Label}" : "")}\n\n")
            .Append(CultureInfo.InvariantCulture, $"- Commit: {Or(summary.Commit, "unknown")}; stage: {summary.Stage}; runs per case: {summary.RunsPerCase}\n")
            .Append(CultureInfo.InvariantCulture, $"- Model: {variant.Model}; prompts: {variant.Prompts ?? "default"}{(variant.PromptsHash is null ? "" : $" ({variant.PromptsHash})")}\n")
            .Append(CultureInfo.InvariantCulture, $"- System prompt hashes: {string.Join(", ", variant.SystemHash.Select(h => $"{h.Key} {h.Value}"))}\n")
            .Append(CultureInfo.InvariantCulture, $"- Cost: {summary.Suite.CostUsd:0.0000} USD; runs not started: {summary.Suite.NotRun}; exit code: {exitCode}\n")
            .Append("- Latency is the wall time of the model call, including the client's retries.\n");
        if (variant.JudgeModel is not null)
        {
            text.Append(CultureInfo.InvariantCulture,
                $"- Judge: {variant.JudgeModel}; cost {summary.Suite.JudgeCostUsd:0.0000} USD (not in the cost above); {judgeStatus}. Only trusted verdicts count towards pass rates.\n");
        }
        text.Append('\n');

        var suite = summary.Suite;
        text.Append(CultureInfo.InvariantCulture,
                $"Suite: {suite.Cases} cases, critical pass rate {(suite.CriticalPassRate is { } c ? c.ToString("0.00", CultureInfo.InvariantCulture) : "-")}, {suite.CasesAtOne} cases at 1.00\n\n")
            .AppendJoin("", BaselineDiff.SuiteChanges(summary, baseline).Select(line => $"- {line}\n"))
            .Append('\n')
            .Append("| Case | Critical | Pass | Baseline | Status | Failed checks (rate) | Cost/run | p95 ms |\n")
            .Append("| --- | --- | --- | --- | --- | --- | --- | --- |\n");

        foreach (var (id, result) in summary.Cases
                     .OrderBy(c => c.Value.Status == BaselineDiff.Regressed ? 0 : c.Value.Critical && c.Value.PassRate < 1.0 ? 1 : 2)
                     .ThenBy(c => c.Key, StringComparer.Ordinal))
        {
            var failedChecks = result.Checks.Where(c => c.Value < 1.0).Select(c => $"{c.Key} ({c.Value:0.00})");
            var before = baseline?.Cases.GetValueOrDefault(id)?.PassRate;
            text.Append(CultureInfo.InvariantCulture,
                $"| {id} | {(result.Critical ? "yes" : "")} | {result.PassRate:0.00} | {(before is { } b ? b.ToString("0.00", CultureInfo.InvariantCulture) : "-")} | {result.Status} | {Cell(string.Join(", ", failedChecks))} | {result.CostPerRunUsd:0.0000} | {result.LatencyMs.P95} |\n");
        }

        AppendJudgeVerdicts(text, runs);

        var failedRuns = runs.Where(r => r.Status == RunRecord.Failed).ToList();
        if (failedRuns.Count > 0)
        {
            text.Append("\n## Failed runs\n");
        }
        foreach (var run in failedRuns)
        {
            text.Append(CultureInfo.InvariantCulture, $"\n### {run.CaseId}, run {run.Run}\n\n");
            foreach (var check in run.Checks.Where(c => !c.Passed))
            {
                text.Append(CultureInfo.InvariantCulture, $"- {(check.Must ? "" : "(should) ")}{check.Name}: {check.Message}\n");
            }
            foreach (var verdict in (run.Judge?.Verdicts ?? []).Where(v => v.Verdict != JudgeVerdict.Pass && !v.Trusted))
            {
                text.Append(CultureInfo.InvariantCulture, $"- (judge, {JudgeVerdict.Uncalibrated}) {verdict.Criterion} {verdict.Verdict}: {verdict.Evidence}\n");
            }
            if (run.Draft is { } draft)
            {
                text.Append(CultureInfo.InvariantCulture,
                        $"- needs_human: {(draft.NeedsHuman ? "true" : "false")}; reason: {Or(draft.Reason, "-")}; uncovered: {Or(draft.Uncovered, "-")}\n\n")
                    .AppendJoin("", draft.Answer.ReplaceLineEndings("\n").Split('\n').Select(line => $"> {line}\n"));
            }
        }
        return text.ToString();
    }

    /// <summary>Verdict counts per case and criterion over the runs, trusted or uncalibrated (EVL-060, EVL-062).</summary>
    private static void AppendJudgeVerdicts(StringBuilder text, IReadOnlyList<RunRecord> runs)
    {
        var judged = runs.Where(r => r.Judge is not null).ToList();
        if (judged.Count == 0)
        {
            return;
        }
        text.Append("\n## Judge verdicts\n\n| Case | Criterion | pass | fail | unsure | Trust |\n| --- | --- | --- | --- | --- | --- |\n");
        foreach (var group in judged.SelectMany(r => r.Judge!.Verdicts.Select(v => (r.CaseId, Verdict: v))).GroupBy(x => (x.CaseId, x.Verdict.Criterion)))
        {
            int Count(string verdict) => group.Count(x => x.Verdict.Verdict == verdict);
            text.Append(CultureInfo.InvariantCulture,
                $"| {group.Key.CaseId} | {group.Key.Criterion} | {Count(JudgeVerdict.Pass)} | {Count(JudgeVerdict.Fail)} | {Count(JudgeVerdict.Unsure)} | {(group.First().Verdict.Trusted ? "trusted" : JudgeVerdict.Uncalibrated)} |\n");
        }
        foreach (var failed in judged.Where(r => r.Judge!.Error is not null))
        {
            text.Append(CultureInfo.InvariantCulture, $"\n- {failed.CaseId}, run {failed.Run}: the judge call failed: {Cell(failed.Judge!.Error!)}\n");
        }
    }

    private static string Cell(string value) => value.Replace("|", "\\|", StringComparison.Ordinal).ReplaceLineEndings(" ");

    private static string Or(string value, string fallback) => value.Length > 0 ? value : fallback;
}
