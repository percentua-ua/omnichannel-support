using Microsoft.Extensions.Time.Testing;
using SupportHub.Evals;

namespace SupportHub.UnitTests.Evals;

public sealed class EvalArchiveTests : IDisposable
{
    private readonly EvalFixture _fixture = new();

    public EvalArchiveTests()
    {
        // 23:30 UTC is already the next day in a UTC+2 zone: the archive name uses the local date.
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 9, 23, 30, 0, TimeSpan.Zero));
        clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("Invented+2", TimeSpan.FromHours(2), "Invented+2", "Invented+2"));
        _fixture.Clock = clock;
    }

    public void Dispose() => _fixture.Dispose();

    [Fact]
    [Trait("Req", "EVL-036")]
    public async Task Archive_copies_the_summary_into_history_named_by_local_date_and_label()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a"));

        var (exitCode, output) = await _fixture.RunAsync(new FakeAnthropicHandler(), "--update-baseline", "--label", "prompt-v8", "--archive");

        Assert.Equal(0, exitCode);
        Assert.True(File.Exists(_fixture.Paths.BaselineFile));
        var archived = Path.Combine(_fixture.Paths.HistoryRoot, "2026-12-10-prompt-v8.md");
        var summary = File.ReadAllText(Path.Combine(_fixture.ResultsFolder, "summary.md"));
        Assert.Equal(summary, File.ReadAllText(archived));
        // The header block is summary.md's own: date, commit, label, model, runs per case and exit code, not repeated.
        Assert.StartsWith("# Eval run 2026-12-09 23:30 - prompt-v8\n\n- Commit: ", summary, StringComparison.Ordinal);
        Assert.Contains("runs per case: 3", summary, StringComparison.Ordinal);
        Assert.Contains("- Model: claude-", summary, StringComparison.Ordinal);
        Assert.Contains("exit code: 0", summary, StringComparison.Ordinal);
        Assert.Contains("Archived: ", output, StringComparison.Ordinal);
        Assert.EndsWith("history/2026-12-10-prompt-v8.md", output.Split('\n').Single(l => l.StartsWith("Archived: ", StringComparison.Ordinal)).TrimEnd('\r'), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "EVL-036")]
    public async Task An_existing_archive_is_never_overwritten_and_a_run_without_label_is_named_run()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a"));
        Directory.CreateDirectory(_fixture.Paths.HistoryRoot);
        var existing = Path.Combine(_fixture.Paths.HistoryRoot, "2026-12-10-run.md");
        File.WriteAllText(existing, "kept");

        var first = await _fixture.RunAsync(new FakeAnthropicHandler(), "--runs", "1", "--archive");
        var second = await _fixture.RunAsync(new FakeAnthropicHandler(), "--runs", "1", "--archive");

        Assert.Equal("kept", File.ReadAllText(existing));
        Assert.Equal(
            ["2026-12-10-run-2.md", "2026-12-10-run-3.md", "2026-12-10-run.md"],
            Directory.GetFiles(_fixture.Paths.HistoryRoot).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray());
        Assert.Contains("2026-12-10-run-2.md", first.Output, StringComparison.Ordinal);
        Assert.Contains("2026-12-10-run-3.md", second.Output, StringComparison.Ordinal);
    }

    [Theory]
    [Trait("Req", "EVL-036")]
    [InlineData("--dry-run")]
    [InlineData("--calibrate")]
    [InlineData("--import-labels", "review.jsonl")]
    public async Task Archive_with_dry_run_import_labels_or_calibrate_exits_with_2_before_any_call(params string[] mode)
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a"));
        var handler = new FakeAnthropicHandler();

        var (exitCode, output) = await _fixture.RunAsync(handler, [.. mode, "--archive"]);

        Assert.Equal(2, exitCode);
        Assert.Contains("--archive can't be combined with --dry-run, --import-labels or --calibrate", output, StringComparison.Ordinal);
        Assert.Empty(handler.Calls);
        Assert.False(Directory.Exists(_fixture.Paths.HistoryRoot));
    }

    [Fact]
    [Trait("Req", "EVL-036")]
    public async Task A_quality_failure_is_archived_and_a_run_that_did_not_complete_is_not()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a", critical: true));
        var failing = new FakeAnthropicHandler((_, _) => new FakeReply(FakeReply.Draft("80 UAH!")));

        var qualityFailure = await _fixture.RunAsync(failing, "--runs", "1", "--label", "failing", "--archive");

        Assert.Equal(1, qualityFailure.ExitCode);
        Assert.True(File.Exists(Path.Combine(_fixture.Paths.HistoryRoot, "2026-12-10-failing.md")));

        // 2,000 output tokens on Sonnet 5.5 (10 USD per million) = 0.02 USD per call: the budget stops the run.
        var expensive = new FakeAnthropicHandler((_, _) => new FakeReply(FakeReply.Draft(), InputTokens: 0, OutputTokens: 2000));
        var notCompleted = await _fixture.RunAsync(expensive, "--runs", "3", "--parallel", "1", "--max-cost-usd", "0.03", "--label", "budget", "--archive");

        Assert.Equal(2, notCompleted.ExitCode);
        Assert.Contains("Not archived: run not completed", notCompleted.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("Archived: ", notCompleted.Output, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(_fixture.Paths.HistoryRoot, "2026-12-10-budget.md")));
    }

    [Fact]
    [Trait("Req", "EVL-036")]
    public void The_history_folder_is_committed_next_to_the_baseline()
    {
        var paths = EvalPaths.ForRepository(RepositoryPaths.Root);

        Assert.Equal(RepositoryPaths.Combine("tests", "evals", "history"), paths.HistoryRoot);
        Assert.True(File.Exists(Path.Combine(paths.HistoryRoot, "README.md")));
        Assert.DoesNotContain(File.ReadAllLines(RepositoryPaths.Combine(".gitignore")), l => l.Contains("history", StringComparison.Ordinal));
    }
}
