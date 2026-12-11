using System.Globalization;
using System.Text;
using System.Text.Json;
using SupportHub.Core.Ai;
using SupportHub.Evals.Reporting;
using SupportHub.Evals.Running;

namespace SupportHub.Evals.Grading;

/// <summary>
/// The human review queue (EVL-063): <c>review.md</c> and <c>review.jsonl</c> in the results folder, and the import of
/// the reviewer's labels into <c>test-cases/eval-cases/labels.jsonl</c>.
/// </summary>
internal static class ReviewQueue
{
    public const string UnsureReason = "unsure";
    public const string SampleReason = "sample";
    public const string DisagreementReason = "disagreement";

    public const string MarkdownFile = "review.md";
    public const string JsonLinesFile = "review.jsonl";

    /// <summary>
    /// Every <c>unsure</c> verdict; every trusted verdict that disagrees with the run's must code checks (judge
    /// <c>pass</c> while a code check failed, or <c>fail</c> while all passed); then up to <paramref name="sampleSize"/>
    /// other uncalibrated verdicts in a stable pseudo-random order.
    /// </summary>
    public static List<ReviewItem> Select(IReadOnlyList<RunRecord> runs, IReadOnlyList<DraftRequest> requests, int sampleSize)
    {
        var requestsById = requests.ToDictionary(r => r.Case.Id, StringComparer.Ordinal);
        var items = new List<ReviewItem>();
        var samples = new List<ReviewItem>();
        foreach (var run in runs.Where(r => r is { Draft: not null, Judge.Verdicts.Count: > 0 }))
        {
            var request = requestsById[run.CaseId];
            var failedChecks = run.Checks
                .Where(c => c.Must && !c.Passed && !c.Name.StartsWith(EvalRunner.JudgeCheckPrefix, StringComparison.Ordinal))
                .Select(c => c.Name)
                .ToList();
            foreach (var verdict in run.Judge!.Verdicts)
            {
                var reason = verdict.Verdict == JudgeVerdict.Unsure ? UnsureReason
                    : verdict.Trusted && (verdict.Verdict == JudgeVerdict.Pass) != (failedChecks.Count == 0) ? DisagreementReason
                    : null;
                var item = Item(reason ?? SampleReason, run, request, verdict, failedChecks);
                if (reason is not null)
                {
                    items.Add(item);
                }
                else if (!verdict.Trusted)
                {
                    samples.Add(item);
                }
            }
        }
        items.AddRange(samples
            .OrderBy(i => DraftRequest.Hash($"{i.CaseId}\n{i.Run}\n{i.Criterion}\n{i.DraftHash}"), StringComparer.Ordinal)
            .Take(sampleSize));
        return items;
    }

    public static async Task WriteAsync(string folder, IReadOnlyList<ReviewItem> items, JudgeRubric rubric, CancellationToken cancellationToken)
    {
        await File.WriteAllLinesAsync(Path.Combine(folder, JsonLinesFile),
            items.Select(i => JsonSerializer.Serialize(i with { Question = rubric.Find(i.Criterion)?.Question }, Summary.JsonLines)), cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(folder, MarkdownFile), Render(Path.Combine(folder, JsonLinesFile), items, rubric), cancellationToken);
    }

    /// <summary>
    /// Appends the labelled items of <paramref name="reviewFile"/> to <paramref name="labelsFile"/>. An item whose latest
    /// label (same case, draft, input, criterion and reviewer) is the same is skipped, so importing the same file twice adds
    /// nothing; a different label is appended and supersedes the earlier one (<see cref="Latest"/>). On any error nothing is written.
    /// </summary>
    public static LabelImportResult Import(string reviewFile, string labelsFile, DateOnly today)
    {
        if (!File.Exists(reviewFile))
        {
            return new LabelImportResult(0, 0, 0, 0, [$"{reviewFile} doesn't exist"]);
        }
        var errors = new List<string>();
        var labelled = new List<ReviewItem>();
        var unlabelled = 0;
        var lines = File.ReadAllLines(reviewFile);
        for (var i = 0; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i]))
            {
                continue;
            }
            var where = $"{reviewFile} line {(i + 1).ToString(CultureInfo.InvariantCulture)}";
            ReviewItem? item;
            try
            {
                item = JsonSerializer.Deserialize<ReviewItem>(lines[i], Summary.JsonLines);
            }
            catch (JsonException ex)
            {
                errors.Add($"{where}: {ex.Message}");
                continue;
            }
            var label = item?.Label?.Trim().ToLowerInvariant() ?? "";
            if (item is null || item.Draft?.Answer is null || string.IsNullOrEmpty(item.CaseId) || string.IsNullOrEmpty(item.Criterion))
            {
                errors.Add($"{where}: not a review item");
            }
            else if (label.Length == 0)
            {
                unlabelled++;
            }
            else if (label is not (JudgeVerdict.Pass or JudgeVerdict.Fail))
            {
                errors.Add($"{where}: label '{item.Label}' must be pass or fail");
            }
            else if (string.IsNullOrWhiteSpace(item.Reviewer))
            {
                errors.Add($"{where}: a labelled item needs the reviewer's name in \"reviewer\"");
            }
            else
            {
                labelled.Add(item with { Label = label, Reviewer = item.Reviewer.Trim() });
            }
        }
        var existing = ReadLabels(labelsFile, errors);
        if (errors.Count > 0)
        {
            return new LabelImportResult(0, 0, 0, unlabelled, errors);
        }

        var latest = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var record in existing)
        {
            latest[Key(record)] = record.Label;
        }
        var date = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var appended = new List<LabelRecord>();
        var (added, updated, duplicates) = (0, 0, 0);
        foreach (var item in labelled)
        {
            // The identity is taken from the draft itself, not from the hash in the file, which a reviewer could have changed.
            var record = new LabelRecord(item.CaseId, item.Run, item.Criterion, item.Label, item.JudgeVerdict, item.Reviewer, date,
                DraftHash(item.Draft), item.InputHash, item.Draft, string.IsNullOrWhiteSpace(item.Note) ? null : item.Note.Trim());
            var key = Key(record);
            if (!latest.TryGetValue(key, out var before))
            {
                added++;
            }
            else if (before != record.Label)
            {
                updated++;
            }
            else
            {
                duplicates++;
                continue;
            }
            latest[key] = record.Label;
            appended.Add(record);
        }
        if (appended.Count > 0)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(labelsFile))!);
            // A file edited by hand may lack the final line break; without one the first new line would join its last line.
            var separator = EndsWithoutNewline(labelsFile) ? "\n" : "";
            File.AppendAllText(labelsFile, separator + string.Concat(appended.Select(r => JsonSerializer.Serialize(r, Summary.JsonLines) + "\n")));
        }
        return new LabelImportResult(added, updated, duplicates, unlabelled, []);
    }

    /// <summary>Every line of <paramref name="labelsFile"/> (none when it doesn't exist); a line that is not a label is an error naming the file and line.</summary>
    public static List<LabelRecord> ReadLabels(string labelsFile, List<string> errors)
    {
        if (!File.Exists(labelsFile))
        {
            return [];
        }
        var labels = new List<LabelRecord>();
        var lines = File.ReadAllLines(labelsFile);
        for (var i = 0; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i]))
            {
                continue;
            }
            var where = $"{labelsFile} line {(i + 1).ToString(CultureInfo.InvariantCulture)}";
            try
            {
                var label = JsonSerializer.Deserialize<LabelRecord>(lines[i], Summary.JsonLines);
                if (label?.Draft?.Answer is null || string.IsNullOrEmpty(label.CaseId) || string.IsNullOrEmpty(label.Criterion)
                    || label.Label is not (JudgeVerdict.Pass or JudgeVerdict.Fail) || label.Reviewer is null || label.InputHash is null)
                {
                    errors.Add($"{where}: not a label (caseId, criterion, label pass or fail, reviewer, inputHash and draft are required)");
                    continue;
                }
                labels.Add(label);
            }
            catch (JsonException ex)
            {
                errors.Add($"{where}: {ex.Message}");
            }
        }
        return labels;
    }

    /// <summary>
    /// The label that counts for each item: the last line per case, draft, input, criterion and reviewer, so a corrected
    /// label supersedes the earlier one (EVL-063). Every reader of <c>labels.jsonl</c> goes through this.
    /// </summary>
    public static List<LabelRecord> Latest(IEnumerable<LabelRecord> labels) =>
        labels.GroupBy(Key, StringComparer.Ordinal).Select(g => g.Last()).ToList();

    /// <summary>
    /// The identity of a draft: its answer, <c>needs_human</c>, <c>reason</c> and <c>uncovered</c> - what the judge and the
    /// reviewer see. Two drafts with the same answer but another hand-off are different items.
    /// </summary>
    public static string DraftHash(DraftView draft) =>
        DraftRequest.Hash(JsonSerializer.Serialize(new object[] { draft.Answer, draft.NeedsHuman, draft.Reason, draft.Uncovered }));

    // Derived from the draft, not the stored hash, so every reader identifies a draft the same way.
    private static string Key(LabelRecord r) => $"{r.CaseId}\n{DraftHash(r.Draft)}\n{r.InputHash}\n{r.Criterion}\n{r.Reviewer}";

    private static bool EndsWithoutNewline(string file)
    {
        if (!File.Exists(file))
        {
            return false;
        }
        using var stream = File.OpenRead(file);
        if (stream.Length == 0)
        {
            return false;
        }
        stream.Seek(-1, SeekOrigin.End);
        return stream.ReadByte() != '\n';
    }

    private static ReviewItem Item(string reason, RunRecord run, DraftRequest request, JudgeVerdict verdict, List<string> failedChecks) =>
        new(reason, run.CaseId, run.Run, verdict.Criterion,
            request.Case.Judge.FirstOrDefault(j => j.Rubric == verdict.Criterion)?.Expect ?? "",
            verdict.Verdict, verdict.Evidence, verdict.Trusted, reason == DisagreementReason ? failedChecks : [],
            run.Draft!, DraftHash(run.Draft!), DraftRequest.Hash(request.User), "", "",
            request.Case.Title, DraftPrompts.Transcript(request.History),
            [.. request.Hits.Select(h => string.Join(" > ", [h.Chunk.Title, .. h.Chunk.HeadingPath]) + ": " + h.Chunk.Text)]);

    private static string Render(string jsonLinesFile, IReadOnlyList<ReviewItem> items, JudgeRubric rubric)
    {
        var text = new StringBuilder("# Review queue\n\n")
            .Append("Label each item `pass` or `fail`: does the draft meet the criterion as the case's expect describes? ")
            .Append("Write the label into `label` and your name into `reviewer` of the same item in `review.jsonl`, then run\n\n")
            .Append(CultureInfo.InvariantCulture, $"    dotnet run --project tests/evals/SupportHub.Evals -- --import-labels {jsonLinesFile}\n\n")
            .Append("Items left without a label are skipped. The labels go to `test-cases/eval-cases/labels.jsonl` and calibrate the judge (`--calibrate`).\n");
        if (items.Count == 0)
        {
            return text.Append("\nNo items to review in this run.\n").ToString();
        }
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var why = item.Reason switch
            {
                UnsureReason => "the judge was unsure",
                DisagreementReason => item.FailedChecks.Count > 0
                    ? $"the trusted judge verdict disagrees with the failed code checks {string.Join(", ", item.FailedChecks)}"
                    : "the trusted judge verdict fails a run whose code checks all passed",
                _ => "sampled uncalibrated verdict, for calibration"
            };
            text.Append(CultureInfo.InvariantCulture, $"\n## {i + 1}. {item.CaseId}, run {item.Run} - {item.Criterion}\n\n");
            AppendContext(text, item);
            text.Append(CultureInfo.InvariantCulture, $"- Why: {why}\n")
                .Append(CultureInfo.InvariantCulture, $"- Criterion: {rubric.Find(item.Criterion)?.Question ?? item.Criterion}\n")
                .Append(CultureInfo.InvariantCulture, $"- Expect: {item.Expect}\n")
                .Append(CultureInfo.InvariantCulture, $"- Judge: {item.JudgeVerdict}{(item.Trusted ? "" : $" ({JudgeVerdict.Uncalibrated})")} - {item.Evidence}\n")
                .Append(CultureInfo.InvariantCulture,
                    $"- needs_human: {(item.Draft.NeedsHuman ? "true" : "false")}; reason: {Or(item.Draft.Reason)}; uncovered: {Or(item.Draft.Uncovered)}\n\n")
                .AppendJoin("", item.Draft.Answer.ReplaceLineEndings("\n").Split('\n').Select(line => $"> {line}\n"))
                .Append("\nLabel:\n");
        }
        return text.ToString();
    }

    /// <summary>What the customer asked and what the model had to answer from, so an item can be judged without the case file.</summary>
    internal static void AppendContext(StringBuilder text, ReviewItem item)
    {
        if (!string.IsNullOrEmpty(item.Title))
        {
            text.Append(CultureInfo.InvariantCulture, $"- Case: {item.Title}\n");
        }
        if (!string.IsNullOrEmpty(item.Conversation))
        {
            text.Append("- Conversation:\n\n")
                .AppendJoin("", item.Conversation.ReplaceLineEndings("\n").Split('\n').Select(line => $"    {line}\n"))
                .Append('\n');
        }
        if (item.Sources is { Count: > 0 } sources)
        {
            text.Append(CultureInfo.InvariantCulture, $"<details><summary>Sources ({sources.Count})</summary>\n\n")
                .AppendJoin("", sources.Select((s, n) => $"{n + 1}. {s.ReplaceLineEndings(" ")}\n"))
                .Append("\n</details>\n\n");
        }
    }

    private static string Or(string value) => value.Length > 0 ? value : "-";
}
