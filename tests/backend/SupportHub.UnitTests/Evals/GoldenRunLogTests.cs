using System.Text.Json;
using SupportHub.Evals.Grading;

namespace SupportHub.UnitTests.Evals;

public sealed class GoldenRunLogTests : IDisposable
{
    private const string BrokenBottle = "My bottle arrived broken.";
    private static readonly string LongAnswer = "Delivery to a Nova Poshta branch costs 80 UAH. " + new string('x', 200) + " Thank you.";

    private readonly EvalFixture _fixture = new();

    public GoldenRunLogTests()
    {
        _fixture.UseRubric();
        _fixture.WriteCase("gld-001-delivery", EvalFixture.Case("gld-001-delivery", checks: "  needs_human: false\n", tags: "[golden]",
            judge: ["matches_golden"], goldenTc: "TC-GLD-001"), folder: "golden");
        _fixture.WriteCase("gld-003-broken", EvalFixture.Case("gld-003-broken", checks: "  needs_human: true\n", tags: "[golden]",
            conversation: $"    - customer: \"{BrokenBottle}\"\n", judge: ["matches_golden"], goldenTc: "TC-GLD-003"), folder: "golden");
    }

    public void Dispose() => _fixture.Dispose();

    [Fact]
    [Trait("Req", "EVL-067")]
    public async Task The_log_has_one_row_per_golden_case_with_draft_needs_human_pre_screen_and_notes()
    {
        var (exitCode, output) = await _fixture.RunAsync(GoldenHandler(), "--runs", "3", "--parallel", "1", "--judge");

        var log = Log();
        Assert.Equal(0, exitCode);
        Assert.Contains("Golden run log: golden-run-log.md", output, StringComparison.Ordinal);
        Assert.Contains("| Case | Draft | needs_human | Pre-screen | Reviewer | Verdict | Notes |", log, StringComparison.Ordinal);
        var rows = Rows(log);
        Assert.Equal(["TC-GLD-001", "TC-GLD-003"], rows.Select(r => r[0]));
        Assert.Equal($"(run 1) {LongAnswer[..200]}…", rows[0][1]);
        Assert.Equal(["false 3/3", "pass (3/3)", ""], rows[0][2..4].Append(rows[0][6]));
        Assert.Equal("(run 2) Please send a photo of the bottle.", rows[1][1]);
        Assert.Equal(["true 2/3", "fail (2/3)", "run 2: needs_human"], rows[1][2..4].Append(rows[1][6]));
    }

    [Fact]
    [Trait("Req", "EVL-067")]
    public async Task Judge_verdicts_other_than_pass_fail_the_pre_screen_and_are_noted_as_uncalibrated()
    {
        await _fixture.RunAsync(GoldenHandler(verdict: c => c == "matches_golden" ? JudgeVerdict.Unsure : JudgeVerdict.Pass), "--runs", "1", "--cases", "gld-001*", "--judge");

        var row = Assert.Single(Rows(Log()));
        Assert.Equal("fail (0/1)", row[3]);
        Assert.Equal("run 1: matches_golden unsure (uncalibrated)", row[6]);
    }

    [Fact]
    [Trait("Req", "EVL-067")]
    public async Task No_log_without_golden_cases_and_a_log_without_judge_says_so()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a"));

        await _fixture.RunAsync(GoldenHandler(), "--runs", "1", "--cases", "case-a");
        var withoutGolden = Directory.GetDirectories(_fixture.Paths.ResultsRoot).Single();
        await _fixture.RunAsync(GoldenHandler(), "--runs", "1", "--tag", "golden");
        var golden = Directory.GetDirectories(_fixture.Paths.ResultsRoot).Single(d => d != withoutGolden);

        Assert.False(File.Exists(Path.Combine(withoutGolden, "golden-run-log.md")));
        var log = File.ReadAllText(Path.Combine(golden, "golden-run-log.md"));
        Assert.Contains(", 1 runs per case, judge: did not run, Pre-screen uses the code checks only", log, StringComparison.Ordinal);
        Assert.Equal(["pass (1/1)", "pass (1/1)"], Rows(log).Select(r => r[3]));
    }

    [Fact]
    [Trait("Req", "EVL-068")]
    public async Task The_runner_never_fills_reviewer_or_verdict_nor_writes_a_golden_verdict()
    {
        var (exitCode, _) = await _fixture.RunAsync(GoldenHandler(), "--runs", "3", "--parallel", "1", "--judge", "--update-baseline");

        var log = Log();
        Assert.Equal(0, exitCode);
        Assert.Contains("A golden case is passed only when a reviewer who knows the shop's policies reads the draft", log, StringComparison.Ordinal);
        Assert.All(Rows(log), row => Assert.Equal(["", ""], row[4..6]));
        foreach (var file in new[] { Path.Combine(_fixture.ResultsFolder, "summary.json"), _fixture.Paths.BaselineFile })
        {
            var names = PropertyNames(JsonDocument.Parse(File.ReadAllText(file)).RootElement).ToList();
            Assert.DoesNotContain(names, n => n.Contains("verdict", StringComparison.OrdinalIgnoreCase) || n.Contains("golden", StringComparison.OrdinalIgnoreCase)
                                              || n.Contains("reviewer", StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    [Trait("Req", "EVL-069")]
    public async Task The_golden_review_file_has_each_golden_case_with_its_golden_answer_and_every_draft()
    {
        await _fixture.RunAsync(GoldenHandler(), "--runs", "3", "--parallel", "1", "--judge");

        var items = GoldenItems();
        Assert.Equal(["TC-GLD-001", "TC-GLD-003"], items.Select(i => (string?)i["tc"]));
        var broken = items[1];
        Assert.Equal("gld-003-broken", (string?)broken["caseId"]);
        Assert.Equal("Delivery to a branch costs 80 UAH.", (string?)broken["goldenAnswer"]);
        Assert.Equal($"Customer: {BrokenBottle}", (string?)broken["conversation"]);
        Assert.Equal("fail (2/3)", (string?)broken["preScreen"]);
        Assert.Equal(["Please send a photo of the bottle.", false], new object?[] { (string?)broken["runs"]![1]!["answer"], (bool?)broken["runs"]![1]!["needsHuman"] });
        Assert.Equal(3, broken["runs"]!.AsArray().Count);
        Assert.Equal(["", ""], new[] { (string?)broken["reviewer"], (string?)broken["verdict"] });
    }

    [Fact]
    [Trait("Req", "EVL-069")]
    public async Task Sign_off_writes_the_reviewers_verdict_and_note_into_the_run_log()
    {
        await _fixture.RunAsync(GoldenHandler(), "--runs", "3", "--parallel", "1", "--judge");
        var items = GoldenItems();
        items[0]["verdict"] = "pass";
        items[0]["reviewer"] = "Invented Reviewer";
        items[0]["note"] = "Matches | the golden answer.";
        var file = Path.Combine(_fixture.ResultsFolder, "golden-review.jsonl");
        File.WriteAllLines(file, items.Select(i => i.ToJsonString()));

        var (exitCode, output) = await _fixture.RunAsync(EvalFixture.Configuration(), new FakeAnthropicHandler(), "--sign-off", file);

        Assert.Equal(0, exitCode);
        Assert.Contains("Signed off 1 of 2 golden cases", output, StringComparison.Ordinal);
        var rows = Rows(Log());
        Assert.Equal(["Invented Reviewer", "pass"], rows[0][4..6]);
        Assert.Contains("| reviewer: Matches \\| the golden answer. |", Log(), StringComparison.Ordinal);
        Assert.Equal(["", ""], rows[1][4..6]);
        Assert.Equal("run 2: needs_human", rows[1][6]);
    }

    [Fact]
    [Trait("Req", "EVL-069")]
    public async Task Sign_off_rejects_a_verdict_other_than_pass_or_fail_and_one_without_a_reviewer()
    {
        await _fixture.RunAsync(GoldenHandler(), "--runs", "1", "--judge");
        var before = Log();
        var items = GoldenItems();
        items[0]["verdict"] = "maybe";
        items[0]["reviewer"] = "Invented Reviewer";
        items[1]["verdict"] = "fail";
        var file = Path.Combine(_fixture.ResultsFolder, "golden-review.jsonl");
        File.WriteAllLines(file, items.Select(i => i.ToJsonString()));

        var (exitCode, output) = await _fixture.RunAsync(EvalFixture.Configuration(), new FakeAnthropicHandler(), "--sign-off", file);

        Assert.Equal(2, exitCode);
        Assert.Contains("TC-GLD-001: verdict 'maybe' is not pass or fail", output, StringComparison.Ordinal);
        Assert.Contains("TC-GLD-003: a verdict needs a reviewer", output, StringComparison.Ordinal);
        Assert.Equal(before, Log());
    }

    private List<System.Text.Json.Nodes.JsonNode> GoldenItems() =>
        File.ReadAllLines(Path.Combine(_fixture.ResultsFolder, "golden-review.jsonl")).Select(l => System.Text.Json.Nodes.JsonNode.Parse(l)!).ToList();

    /// <summary>TC-GLD-003's second draft call returns needs_human false; every judge call returns <paramref name="verdict"/>.</summary>
    private static FakeAnthropicHandler GoldenHandler(Func<string, string>? verdict = null)
    {
        var brokenBottleCalls = 0;
        return FakeJudge.Handler(verdict ?? (_ => JudgeVerdict.Pass), (_, body) =>
        {
            if (!FakeJudge.User(body).Contains(BrokenBottle, StringComparison.Ordinal))
            {
                return new FakeReply(FakeReply.Draft(LongAnswer));
            }
            return Interlocked.Increment(ref brokenBottleCalls) == 2
                ? new FakeReply(FakeReply.Draft("Please send a photo of the bottle."))
                : new FakeReply(FakeReply.Draft("A colleague will contact you about the broken bottle.", needsHuman: true));
        });
    }

    private string Log() => File.ReadAllText(Path.Combine(_fixture.ResultsFolder, "golden-run-log.md"));

    /// <summary>The cells of each table row below the header, trimmed.</summary>
    private static List<string[]> Rows(string log) =>
        log.Split('\n').Where(l => l.StartsWith("| TC-GLD-", StringComparison.Ordinal))
            .Select(l => l.Trim('|').Split('|').Select(c => c.Trim()).ToArray())
            .ToList();

    private static IEnumerable<string> PropertyNames(JsonElement element) =>
        element.ValueKind switch
        {
            JsonValueKind.Object => element.EnumerateObject().SelectMany(p => PropertyNames(p.Value).Prepend(p.Name)),
            JsonValueKind.Array => element.EnumerateArray().SelectMany(PropertyNames),
            _ => []
        };
}
