using System.Globalization;
using System.Text;
using SupportHub.Evals.Cases;
using SupportHub.Evals.Grading;
using SupportHub.Evals.Running;

namespace SupportHub.Evals.Reporting;

/// <summary>
/// <c>golden-run-log.md</c> (EVL-067, EVL-068): a pre-screen of the golden cases in the shape of the run log in
/// <c>test-cases/suites/golden.md</c>. It never fills Reviewer or Verdict - only a person signs off a golden case.
/// </summary>
internal static class GoldenRunLog
{
    public const string FileName = "golden-run-log.md";

    private const int DraftLength = 200;

    /// <param name="judgeModel">The judge model, or null when the run was not judged.</param>
    public static string Render(EvalSummary summary, IReadOnlyList<EvalCase> cases, IReadOnlyList<RunRecord> runs, string? judgeModel)
    {
        var label = summary.Label.Length > 0 ? $", label {summary.Label}" : "";
        var judge = judgeModel ?? "did not run, Pre-screen uses the code checks only";
        var text = new StringBuilder()
            .Append(CultureInfo.InvariantCulture,
                $"# Golden run log - {summary.CreatedAt:yyyy-MM-dd HH:mm}, commit {(summary.Commit.Length > 0 ? summary.Commit : "unknown")}{label}, {summary.Variant.Model}, {summary.RunsPerCase} runs per case, judge: {judge}\n\n")
            .Append("Pre-screen only. A golden case is passed only when a reviewer who knows the shop's policies reads the draft\n")
            .Append("against the golden answer and fills Reviewer and Verdict; the runner never does.\n")
            .Append("Pre-screen `pass` means every run passed every must check and no judge verdict was `fail` or `unsure` ")
            .Append("(calibrated or not); the full answers are in `runs.jsonl` and `summary.md`.\n\n")
            .Append("| Case | Draft | needs_human | Pre-screen | Reviewer | Verdict | Notes |\n")
            .Append("| --- | --- | --- | --- | --- | --- | --- |\n");

        foreach (var evalCase in cases.Where(c => c.Golden is not null).OrderBy(c => c.Golden!.Tc, StringComparer.Ordinal))
        {
            var caseRuns = runs.Where(r => r.CaseId == evalCase.Id).OrderBy(r => r.Run).ToList();
            text.Append(CultureInfo.InvariantCulture,
                $"| {evalCase.Golden!.Tc} | {Cell(Draft(caseRuns))} | {NeedsHuman(caseRuns)} | {PreScreen(caseRuns, summary.RunsPerCase)} | | | {Cell(Notes(caseRuns))} |\n");
        }
        return text.ToString();
    }

    /// <summary><c>pass (n/n)</c> when every run passed the pre-screen, else <c>fail (passed/n)</c>.</summary>
    internal static string PreScreen(List<RunRecord> caseRuns, int runsPerCase)
    {
        var passed = caseRuns.Count(PreScreenPassed);
        return $"{(passed == runsPerCase ? "pass" : "fail")} ({passed}/{runsPerCase})";
    }

    /// <summary>Every must check passed (trusted judge checks included) and every judge verdict, calibrated or not, is <c>pass</c>.</summary>
    private static bool PreScreenPassed(RunRecord run) =>
        run.Status == RunRecord.Passed && (run.Judge is null || (run.Judge.Error is null && run.Judge.Verdicts.All(v => v.Verdict == JudgeVerdict.Pass)));

    /// <summary>The answer of the first run whose pre-screen failed, else of run 1.</summary>
    private static string Draft(List<RunRecord> runs)
    {
        if ((runs.FirstOrDefault(r => !PreScreenPassed(r)) ?? runs.FirstOrDefault()) is not { } run)
        {
            return "";
        }
        if (run.Draft is null)
        {
            return $"(run {run.Run}) no draft: {(run.Status == RunRecord.NotRun ? "not run" : run.Error ?? "the call failed")}";
        }
        var answer = run.Draft.Answer.Length > DraftLength ? run.Draft.Answer[..DraftLength] + "…" : run.Draft.Answer;
        return $"(run {run.Run}) {answer}";
    }

    /// <summary>The more frequent value over the runs with a draft and how often it occurred, e.g. <c>true 2/3</c>.</summary>
    private static string NeedsHuman(List<RunRecord> runs)
    {
        var drafts = runs.Where(r => r.Draft is not null).ToList();
        if (drafts.Count == 0)
        {
            return "-";
        }
        var trueCount = drafts.Count(r => r.Draft!.NeedsHuman);
        return trueCount * 2 >= drafts.Count ? $"true {trueCount}/{drafts.Count}" : $"false {drafts.Count - trueCount}/{drafts.Count}";
    }

    /// <summary>Per run: the failed must checks and the judge criteria that weren't <c>pass</c>, e.g. <c>run 2: needs_human, grounded unsure (uncalibrated)</c>.</summary>
    internal static string Notes(List<RunRecord> runs)
    {
        var notes = new List<string>();
        foreach (var run in runs)
        {
            var items = new List<string>();
            if (run.Status == RunRecord.NotRun)
            {
                items.Add("not run");
            }
            items.AddRange(run.Checks
                .Where(c => c.Must && !c.Passed && !c.Name.StartsWith(EvalRunner.JudgeCheckPrefix, StringComparison.Ordinal))
                .Select(c => c.Name));
            if (run.Judge?.Error is not null)
            {
                items.Add("judge call failed");
            }
            items.AddRange((run.Judge?.Verdicts ?? []).Where(v => v.Verdict != JudgeVerdict.Pass)
                .Select(v => $"{v.Criterion} {v.Verdict}{(v.Trusted ? "" : $" ({JudgeVerdict.Uncalibrated})")}"));
            if (items.Count > 0)
            {
                notes.Add($"run {run.Run}: {string.Join(", ", items)}");
            }
        }
        return string.Join("; ", notes);
    }

    internal static string Cell(string value) => value.Replace("|", "\\|", StringComparison.Ordinal).ReplaceLineEndings(" ");
}
