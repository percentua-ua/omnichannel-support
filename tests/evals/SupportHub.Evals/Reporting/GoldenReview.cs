using System.Text.Json;
using System.Text.RegularExpressions;
using SupportHub.Core.Ai;
using SupportHub.Evals.Cases;
using SupportHub.Evals.Running;

namespace SupportHub.Evals.Reporting;

/// <summary>
/// EVL-069: <c>golden-review.jsonl</c>, the golden cases of a run for a reviewer to sign off (in
/// <c>tests/evals/judge-labeler.html</c> or by hand), and <c>--sign-off</c>, which copies the reviewer's verdicts into the
/// run's <c>golden-run-log.md</c>. The runner itself still never fills Reviewer or Verdict (EVL-068).
/// </summary>
internal static partial class GoldenReview
{
    public const string FileName = "golden-review.jsonl";

    private const string Pass = "pass";
    private const string Fail = "fail";
    private const string NotePrefix = "reviewer: ";

    public static IReadOnlyList<GoldenReviewItem> Build(IReadOnlyList<EvalCase> cases, IReadOnlyList<DraftRequest> requests, IReadOnlyList<RunRecord> runs, int runsPerCase)
    {
        var history = requests.ToDictionary(r => r.Case.Id, r => r.History, StringComparer.Ordinal);
        return
        [
            .. cases.Where(c => c.Golden is not null).OrderBy(c => c.Golden!.Tc, StringComparer.Ordinal).Select(evalCase =>
            {
                var caseRuns = runs.Where(r => r.CaseId == evalCase.Id).OrderBy(r => r.Run).ToList();
                return new GoldenReviewItem(
                    evalCase.Golden!.Tc, evalCase.Id, evalCase.Title,
                    history.TryGetValue(evalCase.Id, out var messages) ? DraftPrompts.Transcript(messages) : "",
                    evalCase.Golden.Answer, GoldenRunLog.PreScreen(caseRuns, runsPerCase), GoldenRunLog.Notes(caseRuns),
                    [.. caseRuns.Select(r => new GoldenReviewRun(r.Run, r.Draft?.Answer ?? "", r.Draft?.NeedsHuman ?? false, GoldenRunLog.Notes([r])))],
                    "", "");
            })
        ];
    }

    public static Task WriteAsync(string folder, IReadOnlyList<GoldenReviewItem> items, CancellationToken cancellationToken) =>
        File.WriteAllLinesAsync(Path.Combine(folder, FileName), items.Select(i => JsonSerializer.Serialize(i, Summary.JsonLines)), cancellationToken);

    /// <summary>
    /// Copies Reviewer, Verdict and the reviewer's note of every signed-off item into <c>golden-run-log.md</c> next to
    /// <paramref name="reviewFile"/>. Items without a verdict leave their row as it is. Any invalid item stops the whole
    /// sign-off, and the log is then left unchanged.
    /// </summary>
    public static (int SignedOff, int Total, List<string> Errors) SignOff(string reviewFile)
    {
        var errors = new List<string>();
        var logFile = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(reviewFile))!, GoldenRunLog.FileName);
        if (!File.Exists(reviewFile))
        {
            return (0, 0, [$"{reviewFile} doesn't exist"]);
        }
        if (!File.Exists(logFile))
        {
            return (0, 0, [$"{logFile} doesn't exist: --sign-off needs the golden-review.jsonl of a run folder"]);
        }

        var items = new List<GoldenReviewItem>();
        var lines = File.ReadAllLines(reviewFile);
        for (var i = 0; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i]))
            {
                continue;
            }
            try
            {
                items.Add(JsonSerializer.Deserialize<GoldenReviewItem>(lines[i], Summary.JsonLines) ?? throw new JsonException("empty line"));
            }
            catch (JsonException ex)
            {
                errors.Add($"{reviewFile} line {i + 1}: {ex.Message}");
            }
        }
        var signed = items.Where(i => !string.IsNullOrWhiteSpace(i.Verdict)).ToList();
        foreach (var item in signed)
        {
            var verdict = item.Verdict.Trim();
            if (verdict is not (Pass or Fail))
            {
                errors.Add($"{item.Tc}: verdict '{verdict}' is not pass or fail");
            }
            if (string.IsNullOrWhiteSpace(item.Reviewer))
            {
                errors.Add($"{item.Tc}: a verdict needs a reviewer");
            }
        }
        if (errors.Count > 0)
        {
            return (0, items.Count, errors);
        }

        var byTc = signed.ToDictionary(i => i.Tc, StringComparer.Ordinal);
        var log = File.ReadAllLines(logFile);
        var written = 0;
        for (var i = 0; i < log.Length; i++)
        {
            var cells = CellSplit().Split(log[i].Trim().Trim('|')).Select(c => c.Trim()).ToArray();
            if (!log[i].StartsWith("| TC-", StringComparison.Ordinal) || cells.Length != 7 || !byTc.TryGetValue(cells[0], out var item))
            {
                continue;
            }
            // A note from an earlier sign-off is replaced, so signing off again doesn't stack notes.
            var notes = Regex.Replace(cells[6], @"(^|;\s*)" + Regex.Escape(NotePrefix) + ".*$", "");
            if (!string.IsNullOrWhiteSpace(item.Note))
            {
                notes = (notes.Length > 0 ? notes + "; " : "") + GoldenRunLog.Cell(NotePrefix + item.Note.Trim());
            }
            cells[4] = GoldenRunLog.Cell(item.Reviewer.Trim());
            cells[5] = item.Verdict.Trim();
            cells[6] = notes;
            log[i] = "| " + string.Join(" | ", cells) + " |";
            written++;
        }
        File.WriteAllLines(logFile, log);
        return (written, items.Count, errors);
    }

    // Splits a table row on '|' that isn't escaped as '\|'.
    [GeneratedRegex(@"(?<!\\)\|")]
    private static partial Regex CellSplit();
}
