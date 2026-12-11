using System.Text.Json;
using System.Text.Json.Nodes;
using SupportHub.Evals.Grading;
using SupportHub.Evals.Reporting;
using SupportHub.Evals.Running;

namespace SupportHub.UnitTests.Evals;

public sealed class JudgeReviewTests : IDisposable
{
    private readonly EvalFixture _fixture = new();

    public JudgeReviewTests() => _fixture.UseRubric();

    public void Dispose() => _fixture.Dispose();

    [Fact]
    [Trait("Req", "EVL-063")]
    public async Task An_unsure_verdict_goes_to_review_and_its_label_is_imported_once()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a", judge: ["grounded", "no_promise"]));
        var handler = FakeJudge.Handler(c => c == "no_promise" ? JudgeVerdict.Unsure : JudgeVerdict.Pass,
            (_, _) => new FakeReply(FakeReply.Draft("Delivery costs 80 UAH, and we will refund the difference.")));

        await _fixture.RunAsync(handler, "--runs", "1", "--judge", "--sample-for-review", "0");

        var review = File.ReadAllText(Path.Combine(_fixture.ResultsFolder, "review.md"));
        Assert.Contains("## 1. case-a, run 1 - no_promise", review, StringComparison.Ordinal);
        Assert.Contains("- Why: the judge was unsure", review, StringComparison.Ordinal);
        Assert.Contains("- Expect: Invented expectation for no_promise.", review, StringComparison.Ordinal);
        Assert.Contains("- Judge: unsure (uncalibrated) - Evidence for no_promise.", review, StringComparison.Ordinal);
        Assert.Contains("> Delivery costs 80 UAH, and we will refund the difference.", review, StringComparison.Ordinal);
        Assert.Contains("- Case: Invented case case-a", review, StringComparison.Ordinal);
        Assert.Contains("    Customer: How much is delivery to a branch?", review, StringComparison.Ordinal);
        Assert.Contains("Nova Poshta branch: 80 UAH.", review, StringComparison.Ordinal);
        var reviewFile = Path.Combine(_fixture.ResultsFolder, "review.jsonl");
        var item = JsonNode.Parse(Assert.Single(File.ReadAllLines(reviewFile)))!;
        Assert.Equal("Customer: How much is delivery to a branch?", (string?)item["conversation"]);
        Assert.StartsWith("Does it avoid promising", (string?)item["question"], StringComparison.Ordinal);
        item["label"] = "fail";
        item["reviewer"] = "Invented Reviewer";
        File.WriteAllText(reviewFile, item.ToJsonString() + "\n");

        var noCalls = new FakeAnthropicHandler();
        var first = await _fixture.RunAsync(EvalFixture.Configuration(), noCalls, "--import-labels", reviewFile);
        var second = await _fixture.RunAsync(EvalFixture.Configuration(), noCalls, "--import-labels", reviewFile);

        Assert.Equal((0, 0), (first.ExitCode, second.ExitCode));
        Assert.Contains("Imported 1 labels", first.Output, StringComparison.Ordinal);
        Assert.Contains("Imported 0 labels", second.Output, StringComparison.Ordinal);
        var label = JsonNode.Parse(Assert.Single(File.ReadAllLines(_fixture.Paths.LabelsFile)))!;
        Assert.Equal("case-a", (string?)label["caseId"]);
        Assert.Equal("no_promise", (string?)label["criterion"]);
        Assert.Equal("fail", (string?)label["label"]);
        Assert.Equal("unsure", (string?)label["judgeVerdict"]);
        Assert.Equal("Invented Reviewer", (string?)label["reviewer"]);
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}$", (string?)label["date"]);
        Assert.Equal("Delivery costs 80 UAH, and we will refund the difference.", (string?)label["draft"]!["answer"]);
        Assert.Empty(noCalls.Calls);
    }

    [Fact]
    [Trait("Req", "EVL-063")]
    public async Task Review_jsonl_keeps_cyrillic_and_quotes_readable()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a", judge: ["no_promise"]));
        var handler = FakeJudge.Handler(_ => JudgeVerdict.Unsure,
            (_, _) => new FakeReply(FakeReply.Draft("Доставка коштує 80 грн, \"Нова пошта\".")));

        await _fixture.RunAsync(handler, "--runs", "1", "--judge", "--sample-for-review", "0");

        var line = Assert.Single(File.ReadAllLines(Path.Combine(_fixture.ResultsFolder, "review.jsonl")));
        Assert.Contains("Доставка коштує 80 грн", line, StringComparison.Ordinal);
        Assert.DoesNotContain("\\u", line, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "EVL-063")]
    public async Task Uncalibrated_verdicts_are_sampled_up_to_the_limit()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a", judge: ["grounded", "tone"]));

        await _fixture.RunAsync(FakeJudge.Handler(_ => JudgeVerdict.Pass), "--runs", "3", "--judge", "--sample-for-review", "2");

        var items = ReviewLines();
        Assert.Equal(2, items.Count);
        Assert.All(items, i => Assert.Equal("sample", (string?)i["reason"]));
        Assert.Equal(2, items.Select(i => $"{i["run"]}/{i["criterion"]}").Distinct().Count());
    }

    [Fact]
    [Trait("Req", "EVL-063")]
    public async Task A_trusted_verdict_that_disagrees_with_the_code_checks_is_queued()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a", checks: "  needs_human: true\n", judge: ["grounded"]));
        _fixture.WriteCalibration(FakeJudge.Model, LlmJudge.HashOf(_fixture.Rubric()), "grounded");

        // The draft has needs_human false, so the code check fails while the trusted judge says pass.
        await _fixture.RunAsync(FakeJudge.Handler(_ => JudgeVerdict.Pass), "--runs", "1", "--judge", "--sample-for-review", "0");

        var item = Assert.Single(ReviewLines());
        Assert.Equal("disagreement", (string?)item["reason"]);
        Assert.Equal(["needs_human"], item["failedChecks"]!.AsArray().Select(c => (string?)c));
        Assert.Contains("disagrees with the failed code checks needs_human", File.ReadAllText(Path.Combine(_fixture.ResultsFolder, "review.md")), StringComparison.Ordinal);
    }

    [Theory]
    [Trait("Req", "EVL-063")]
    [InlineData("maybe", "Invented Reviewer", "label 'maybe' must be pass or fail")]
    [InlineData("pass", "", "a labelled item needs the reviewer's name")]
    public async Task An_import_with_an_invalid_label_or_without_a_reviewer_writes_nothing(string label, string reviewer, string message)
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a", judge: ["grounded"]));
        await _fixture.RunAsync(FakeJudge.Handler(_ => JudgeVerdict.Unsure), "--runs", "1", "--judge");
        var reviewFile = Path.Combine(_fixture.ResultsFolder, "review.jsonl");
        var item = JsonNode.Parse(File.ReadAllLines(reviewFile).Single())!;
        item["label"] = label;
        item["reviewer"] = reviewer;
        File.WriteAllText(reviewFile, item.ToJsonString() + "\n");

        var (exitCode, output) = await _fixture.RunAsync(EvalFixture.Configuration(), new FakeAnthropicHandler(), "--import-labels", reviewFile);

        Assert.Equal(2, exitCode);
        Assert.Contains(message, output, StringComparison.Ordinal);
        Assert.False(File.Exists(_fixture.Paths.LabelsFile));
    }

    [Fact]
    [Trait("Req", "EVL-064")]
    [Trait("Req", "EVL-062")]
    public async Task Calibration_computes_agreement_kappa_and_false_pass_and_the_next_run_trusts_the_criterion()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a", critical: true, judge: ["grounded"]));
        var inputHash = DraftRequest.Hash(_fixture.Request("case-a").User);
        // 40 labels: humans say pass for 0-29 and fail for 30-39; the judge disagrees on 28 and 29 (fail) and on 30 (pass).
        WriteLabels(Enumerable.Range(0, 40).Select(i => Label("case-a", i, "grounded", i < 30 ? JudgeVerdict.Pass : JudgeVerdict.Fail, inputHash)));
        var handler = new FakeAnthropicHandler((_, body) => FakeJudge.Reply(body, _ =>
            int.Parse(FakeJudge.Answer(body).Split(' ')[^1].TrimEnd('.'), System.Globalization.CultureInfo.InvariantCulture) is var i && (i < 28 || i == 30)
                ? JudgeVerdict.Pass
                : JudgeVerdict.Fail));

        var (exitCode, output) = await _fixture.RunAsync(handler, "--calibrate");

        Assert.Equal(0, exitCode);
        Assert.Equal(40, handler.Calls.Count);
        var calibration = JsonSerializer.Deserialize<CalibrationFile>(File.ReadAllText(_fixture.Paths.CalibrationFile), Summary.Json)!;
        Assert.Equal(FakeJudge.Model, calibration.JudgeModel);
        Assert.Equal(LlmJudge.HashOf(_fixture.Rubric()), calibration.RubricHash);
        // Chance agreement (29 * 30 + 11 * 10) / 1600 = 0.6125; kappa (0.925 - 0.6125) / (1 - 0.6125).
        Assert.Equal(new CriterionCalibration(40, 0.925, 0.8065, 0.025, Trusted: true), calibration.Criteria["grounded"]);
        Assert.Equal(new CriterionCalibration(0, 0, 0, 0, Trusted: false), calibration.Criteria["tone"]);
        Assert.Equal(40, calibration.Overall.Labels);
        Assert.Contains("grounded: 40 labels, agreement 0.925, kappa ", output, StringComparison.Ordinal);
        Assert.Contains(", false-pass rate 0.025, trusted", output, StringComparison.Ordinal);

        var judged = await _fixture.RunAsync(FakeJudge.Handler(_ => JudgeVerdict.Fail), "--runs", "1", "--judge");

        Assert.Equal(1, judged.ExitCode);
        Assert.Contains("trusted criteria: grounded", judged.Output, StringComparison.Ordinal);
    }

    [Theory]
    [Trait("Req", "EVL-064")]
    [InlineData(29, 1.0, 0.0, false)]
    [InlineData(30, 0.9, 0.05, true)]
    [InlineData(30, 0.89, 0.0, false)]
    [InlineData(30, 0.95, 0.06, false)]
    public void A_criterion_is_trusted_only_with_enough_labels_agreement_and_few_false_passes(int labels, double agreement, double falsePass, bool trusted) =>
        Assert.Equal(trusted, Calibration.IsTrusted(new CalibrationStats(labels, agreement, 0.5, falsePass), new CalibrationSettings()));

    [Fact]
    [Trait("Req", "EVL-064")]
    public void Labels_of_a_gone_case_a_dropped_criterion_or_a_changed_input_are_skipped()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a", judge: ["grounded"]));
        var request = _fixture.Request("case-a");
        var inputHash = DraftRequest.Hash(request.User);

        var (groups, skipped) = CalibrationRunner.Plan(
        [
            Label("case-a", 1, "grounded", JudgeVerdict.Pass, inputHash),
            Label("case-a", 1, "grounded", JudgeVerdict.Fail, inputHash, reviewer: "Second Reviewer"),
            Label("case-gone", 2, "grounded", JudgeVerdict.Pass, inputHash),
            Label("case-a", 3, "tone", JudgeVerdict.Pass, inputHash),
            Label("case-a", 4, "grounded", JudgeVerdict.Pass, "sha256:old-input")
        ], [request]);

        var group = Assert.Single(groups);
        Assert.Equal(2, group.Labels.Count);
        Assert.Equal(["grounded"], group.Items.Select(i => i.Rubric));
        Assert.Equal(3, skipped.Count);
        Assert.Contains(skipped, s => s.Contains("the case doesn't exist any more", StringComparison.Ordinal));
        Assert.Contains(skipped, s => s.Contains("the case has no judge item tone any more", StringComparison.Ordinal));
        Assert.Contains(skipped, s => s.Contains("the case input changed since it was labelled", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Req", "EVL-064")]
    public async Task Calibrate_without_labels_exits_with_2_and_writes_nothing()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a", judge: ["grounded"]));
        var handler = new FakeAnthropicHandler();

        var (exitCode, output) = await _fixture.RunAsync(handler, "--calibrate");

        Assert.Equal(2, exitCode);
        Assert.Contains("No labels in", output, StringComparison.Ordinal);
        Assert.Empty(handler.Calls);
        Assert.False(File.Exists(_fixture.Paths.CalibrationFile));
    }

    [Fact]
    [Trait("Req", "EVL-063")]
    public async Task Items_that_differ_only_in_needs_human_reason_or_uncovered_are_different_drafts()
    {
        var reviewFile = _fixture.File("review.jsonl", string.Join("\n",
            ReviewLine("case-a", "grounded", JudgeVerdict.Pass),
            ReviewLine("case-a", "grounded", JudgeVerdict.Pass, needsHuman: true),
            ReviewLine("case-a", "grounded", JudgeVerdict.Pass, reason: "Invented reason."),
            ReviewLine("case-a", "grounded", JudgeVerdict.Pass, uncovered: "Invented gap.")) + "\n");

        var (exitCode, output) = await ImportAsync(reviewFile);

        Assert.Equal(0, exitCode);
        Assert.Contains("Imported 4 labels", output, StringComparison.Ordinal);
        Assert.Equal(4, LabelLines().Count);
        Assert.Equal(4, LabelLines().Select(l => (string?)l["draftHash"]).Distinct().Count());
    }

    [Fact]
    [Trait("Req", "EVL-064")]
    public void Labels_of_drafts_that_differ_only_in_needs_human_are_judged_separately()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a", judge: ["grounded"]));
        var request = _fixture.Request("case-a");
        var inputHash = DraftRequest.Hash(request.User);
        var label = Label("case-a", 1, "grounded", JudgeVerdict.Pass, inputHash);

        var (groups, skipped) = CalibrationRunner.Plan([label, label with { Draft = label.Draft with { NeedsHuman = true } }], [request]);

        Assert.Empty(skipped);
        Assert.Equal(2, groups.Count);
        Assert.Single(groups, g => g.Draft.NeedsHuman);
    }

    [Fact]
    [Trait("Req", "EVL-063")]
    [Trait("Req", "EVL-064")]
    public async Task A_corrected_label_is_appended_and_calibration_uses_the_latest_one()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a", judge: ["grounded"]));
        var inputHash = DraftRequest.Hash(_fixture.Request("case-a").User);
        var first = _fixture.File("first.jsonl", ReviewLine("case-a", "grounded", JudgeVerdict.Pass, inputHash: inputHash) + "\n");
        var corrected = _fixture.File("corrected.jsonl", ReviewLine("case-a", "grounded", JudgeVerdict.Fail, inputHash: inputHash) + "\n");

        var added = await ImportAsync(first);
        var updated = await ImportAsync(corrected);
        var again = await ImportAsync(corrected);

        Assert.Equal((0, 0, 0), (added.ExitCode, updated.ExitCode, again.ExitCode));
        Assert.Contains("(1 added, 0 updated)", added.Output, StringComparison.Ordinal);
        Assert.Contains("(0 added, 1 updated)", updated.Output, StringComparison.Ordinal);
        Assert.Contains("(0 added, 0 updated); 1 were already there", again.Output, StringComparison.Ordinal);
        Assert.Equal(["pass", "fail"], LabelLines().Select(l => (string?)l["label"]));

        var handler = new FakeAnthropicHandler((_, body) => FakeJudge.Reply(body, _ => JudgeVerdict.Pass));
        var (exitCode, _) = await _fixture.RunAsync(handler, "--calibrate");

        Assert.Equal(0, exitCode);
        Assert.Single(handler.Calls);
        var grounded = JsonSerializer.Deserialize<CalibrationFile>(File.ReadAllText(_fixture.Paths.CalibrationFile), Summary.Json)!.Criteria["grounded"];
        Assert.Equal(1, grounded.Labels);
        Assert.Equal(1.0, grounded.FalsePass);
    }

    [Fact]
    [Trait("Req", "EVL-063")]
    public async Task A_corrupt_line_in_labels_jsonl_stops_the_import_naming_the_file_and_line()
    {
        var before = JsonSerializer.Serialize(Label("case-a", 1, "grounded", JudgeVerdict.Pass, "sha256:input"), Summary.JsonLines) + "\n{\"caseId\": \n";
        File.WriteAllText(_fixture.Paths.LabelsFile, before);
        var reviewFile = _fixture.File("review.jsonl", ReviewLine("case-b", "grounded", JudgeVerdict.Fail) + "\n");

        var (exitCode, output) = await ImportAsync(reviewFile);

        Assert.Equal(2, exitCode);
        Assert.Contains($"{_fixture.Paths.LabelsFile} line 2:", output, StringComparison.Ordinal);
        Assert.Equal(before, File.ReadAllText(_fixture.Paths.LabelsFile));
    }

    [Fact]
    [Trait("Req", "EVL-063")]
    public async Task A_corrupt_line_in_review_jsonl_stops_the_import_naming_the_file_and_line()
    {
        var reviewFile = _fixture.File("review.jsonl", ReviewLine("case-a", "grounded", JudgeVerdict.Fail) + "\n{\"caseId\": \n");

        var (exitCode, output) = await ImportAsync(reviewFile);

        Assert.Equal(2, exitCode);
        Assert.Contains($"{reviewFile} line 2:", output, StringComparison.Ordinal);
        Assert.False(File.Exists(_fixture.Paths.LabelsFile));
    }

    [Fact]
    [Trait("Req", "EVL-064")]
    public async Task Calibrate_with_a_corrupt_labels_file_exits_with_2_naming_the_file_and_line()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a", judge: ["grounded"]));
        File.WriteAllText(_fixture.Paths.LabelsFile,
            JsonSerializer.Serialize(Label("case-a", 1, "grounded", JudgeVerdict.Pass, "sha256:input"), Summary.JsonLines) + "\nnull\n");
        var handler = new FakeAnthropicHandler();

        var (exitCode, output) = await _fixture.RunAsync(handler, "--calibrate");

        Assert.Equal(2, exitCode);
        Assert.Contains($"{_fixture.Paths.LabelsFile} line 2:", output, StringComparison.Ordinal);
        Assert.Empty(handler.Calls);
        Assert.False(File.Exists(_fixture.Paths.CalibrationFile));
    }

    [Fact]
    [Trait("Req", "EVL-063")]
    public async Task An_import_onto_a_labels_file_without_a_trailing_newline_keeps_every_line_intact()
    {
        File.WriteAllText(_fixture.Paths.LabelsFile, JsonSerializer.Serialize(Label("case-a", 1, "grounded", JudgeVerdict.Pass, "sha256:input"), Summary.JsonLines));
        var reviewFile = _fixture.File("review.jsonl", ReviewLine("case-b", "grounded", JudgeVerdict.Fail) + "\n");

        var (exitCode, _) = await ImportAsync(reviewFile);

        Assert.Equal(0, exitCode);
        Assert.Equal(["case-a", "case-b"], LabelLines().Select(l => (string?)l["caseId"]));
    }

    private static LabelRecord Label(string caseId, int index, string criterion, string label, string inputHash, string reviewer = "Invented Reviewer")
    {
        var answer = $"Invented answer {index}.";
        return new LabelRecord(caseId, index, criterion, label, JudgeVerdict.Unsure, reviewer, "2026-12-09", DraftRequest.Hash(answer), inputHash,
            new DraftView(answer, false, "", "", "en", 0.9));
    }

    private void WriteLabels(IEnumerable<LabelRecord> labels) =>
        File.WriteAllLines(_fixture.Paths.LabelsFile, labels.Select(l => JsonSerializer.Serialize(l, Summary.JsonLines)));

    /// <summary>A labelled line of a <c>review.jsonl</c>, without hashes: the import derives the draft's identity from the draft itself.</summary>
    [Fact]
    [Trait("Req", "EVL-063")]
    public async Task A_reviewer_note_is_kept_with_the_label_and_left_out_when_empty()
    {
        var withNote = JsonNode.Parse(ReviewLine("case-a", "grounded", JudgeVerdict.Fail))!;
        withNote["note"] = "Invented note: the price is right, the wording is not.";
        var reviewFile = _fixture.File("review.jsonl",
            withNote.ToJsonString() + "\n" + ReviewLine("case-b", "grounded", JudgeVerdict.Pass) + "\n");

        var (exitCode, _) = await ImportAsync(reviewFile);

        Assert.Equal(0, exitCode);
        var labels = LabelLines();
        Assert.Equal("Invented note: the price is right, the wording is not.", (string?)labels[0]["note"]);
        Assert.False(labels[1].AsObject().ContainsKey("note"));
    }

    private static string ReviewLine(
        string caseId, string criterion, string label, string answer = "Invented answer.", bool needsHuman = false, string reason = "",
        string uncovered = "", string inputHash = "sha256:input", string reviewer = "Invented Reviewer") =>
        new JsonObject
        {
            ["reason"] = ReviewQueue.SampleReason,
            ["caseId"] = caseId,
            ["run"] = 1,
            ["criterion"] = criterion,
            ["expect"] = "",
            ["judgeVerdict"] = JudgeVerdict.Pass,
            ["evidence"] = "",
            ["trusted"] = false,
            ["failedChecks"] = new JsonArray(),
            ["draft"] = new JsonObject
            {
                ["answer"] = answer,
                ["needsHuman"] = needsHuman,
                ["reason"] = reason,
                ["uncovered"] = uncovered,
                ["language"] = "en",
                ["confidence"] = 0.9
            },
            ["inputHash"] = inputHash,
            ["label"] = label,
            ["reviewer"] = reviewer
        }.ToJsonString();

    private Task<(int ExitCode, string Output)> ImportAsync(string reviewFile) =>
        _fixture.RunAsync(EvalFixture.Configuration(), new FakeAnthropicHandler(), "--import-labels", reviewFile);

    private List<JsonNode> LabelLines() =>
        File.ReadAllLines(_fixture.Paths.LabelsFile).Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => JsonNode.Parse(l)!).ToList();

    private List<JsonNode> ReviewLines() =>
        File.ReadAllLines(Path.Combine(_fixture.ResultsFolder, "review.jsonl")).Select(l => JsonNode.Parse(l)!).ToList();
}
