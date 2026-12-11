using System.Text.Json;
using System.Text.Json.Nodes;
using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using SupportHub.Common.Enums;
using SupportHub.Common.Tenancy;
using SupportHub.Core.Ai;
using SupportHub.Core.Knowledge;
using SupportHub.Core.Tenancy;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Mongo;
using SupportHub.DataLayer.Repositories;
using SupportHub.Evals;
using SupportHub.Evals.Cases;
using SupportHub.Evals.Reporting;
using SupportHub.Evals.Running;

namespace SupportHub.UnitTests.Evals;

public sealed class EvalRunnerTests : IDisposable
{
    private readonly EvalFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Fact]
    [Trait("Req", "EVL-002")]
    public async Task The_request_is_the_production_draft_request_for_the_case()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a"));
        var handler = new FakeAnthropicHandler();

        await _fixture.RunAsync(handler, "--runs", "1");

        var request = JsonNode.Parse(handler.Calls.Single().Body)!;
        var prompts = PerfumePrompts();
        Assert.Equal(DraftPrompts.DraftSystemBlocks(prompts), request["system"]!.AsArray().Select(b => (string?)b!["text"]));
        var transcript = DraftPrompts.Transcript([new Message { Direction = MessageDirection.Inbound, Text = "How much is delivery to a branch?" }]);
        List<KnowledgeHit> hits =
        [
            new(new KnowledgeChunk { Title = "Shipping and delivery", HeadingPath = ["Delivery options and prices"], Text = "Nova Poshta branch: 80 UAH." }, 1),
            new(new KnowledgeChunk { Title = "Payment", Text = "Cash on delivery is available." }, 1)
        ];
        Assert.Equal(DraftPrompts.DraftUser(transcript, hits, []), (string?)request["messages"]![0]!["content"]);
        Assert.True(JsonNode.DeepEquals(DraftPrompts.DraftSchema, request["output_config"]!["format"]!["schema"]));
        Assert.Equal("claude-sonnet-5-5", (string?)request["model"]);
    }

    [Fact]
    [Trait("Req", "EVL-002")]
    public async Task The_runner_needs_no_database_and_calls_only_the_anthropic_api()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a"));
        var configuration = EvalFixture.Configuration(("Anthropic:ApiKey", EvalFixture.TestKey));
        var handler = new FakeAnthropicHandler();

        using var services = EvalHost.Services(configuration, EvalHost.AnthropicSettings(configuration, new EvalOptions(), EvalFixture.TestKey), handler);

        var (exitCode, _) = await _fixture.RunAsync(configuration, handler, "--runs", "2");

        // The runner's container has the Anthropic client and nothing of the data layer.
        Assert.NotNull(services.GetService<AnthropicClient>());
        Assert.Null(services.GetService<IMongoClient>());
        Assert.Null(services.GetService<MongoContext>());
        Assert.Null(services.GetService<IConversationRepository>());
        Assert.Equal(0, exitCode);
        Assert.Equal(2, handler.Calls.Count);
        Assert.All(handler.Calls, c => Assert.Equal("https://api.anthropic.com/v1/messages", c.Request.RequestUri!.ToString()));
    }

    [Fact]
    [Trait("Req", "EVL-003")]
    public async Task Without_a_key_the_runner_exits_with_2_before_any_call()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a"));
        var handler = new FakeAnthropicHandler();

        var (exitCode, output) = await _fixture.RunAsync(EvalFixture.Configuration(), handler);

        Assert.Equal(2, exitCode);
        Assert.Contains("No Anthropic API key: set Anthropic__ApiKey or Tenants:<id>:Anthropic:ApiKey in the supporthub-api user secrets", output, StringComparison.Ordinal);
        Assert.Empty(handler.Calls);
    }

    [Fact]
    [Trait("Req", "EVL-003")]
    public async Task A_tenant_key_is_used_and_the_top_level_key_wins_over_it()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a"));
        var tenantOnly = new FakeAnthropicHandler();
        var both = new FakeAnthropicHandler();

        await _fixture.RunAsync(EvalFixture.Configuration(("Tenants:perfume:Anthropic:ApiKey", "tenant-key-invented")), tenantOnly, "--runs", "1");
        await _fixture.RunAsync(
            EvalFixture.Configuration(("Tenants:perfume:Anthropic:ApiKey", "tenant-key-invented"), ("Anthropic:ApiKey", "environment-key-invented")),
            both, "--runs", "1");

        Assert.Equal("tenant-key-invented", tenantOnly.Calls.Single().Request.Headers.GetValues("x-api-key").Single());
        Assert.Equal("environment-key-invented", both.Calls.Single().Request.Headers.GetValues("x-api-key").Single());
    }

    [Fact]
    [Trait("Req", "EVL-004")]
    public async Task A_dry_run_counts_the_calls_and_estimates_the_cost_without_a_key_or_a_call()
    {
        var real = EvalPaths.ForRepository(RepositoryPaths.Root);
        var handler = new FakeAnthropicHandler();
        using var output = new StringWriter();

        var exitCode = await Program.RunAsync(
            ["--cases", "draft-*", "--runs", "3", "--dry-run"],
            new EvalEnvironment(EvalFixture.Configuration(), real with { ResultsRoot = _fixture.Paths.ResultsRoot }, output, handler),
            TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Contains("20 cases, 60 model calls", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("estimated cost", output.ToString(), StringComparison.Ordinal);
        Assert.Empty(handler.Calls);
        Assert.False(Directory.Exists(_fixture.Paths.ResultsRoot));
    }

    [Fact]
    [Trait("Req", "EVL-004")]
    public async Task A_dry_run_names_the_file_and_the_missing_conversation()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a", conversation: "").Replace("  conversation:\n", "", StringComparison.Ordinal));

        var (exitCode, output) = await _fixture.RunAsync(new FakeAnthropicHandler(), "--dry-run");

        Assert.Equal(2, exitCode);
        Assert.Contains("case-a.yaml: input.conversation is missing", output, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "EVL-005")]
    public async Task The_runner_never_reads_standard_input()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a"));
        var original = Console.In;
        Console.SetIn(new ClosedInput());
        try
        {
            var (exitCode, _) = await _fixture.RunAsync(new FakeAnthropicHandler(), "--runs", "1");

            Assert.Equal(0, exitCode);
        }
        finally
        {
            Console.SetIn(original);
        }
    }

    [Fact]
    [Trait("Req", "EVL-023")]
    public async Task A_call_cut_off_at_max_tokens_is_a_failed_run_and_the_others_are_graded()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a"));
        var handler = new FakeAnthropicHandler((call, _) => new FakeReply(FakeReply.Draft(), StopReason: call == 2 ? "max_tokens" : "end_turn"));

        await _fixture.RunAsync(handler, "--runs", "3", "--parallel", "1");

        var runs = RunLines();
        Assert.Equal(0.67, LatestSummary().Cases["case-a"].PassRate);
        var failedCall = runs[1].GetProperty("checks").EnumerateArray().Single(c => c.GetProperty("name").GetString() == "call");
        Assert.False(failedCall.GetProperty("passed").GetBoolean());
        Assert.Contains("max_tokens", failedCall.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Equal("passed", runs[0].GetProperty("status").GetString());
        Assert.Equal("passed", runs[2].GetProperty("status").GetString());
        Assert.True(runs[2].GetProperty("checks").GetArrayLength() > 1);
    }

    [Fact]
    [Trait("Req", "EVL-021")]
    [Trait("Req", "EVL-022")]
    public async Task A_failing_should_check_is_reported_but_never_fails_the_case()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a", checks: "  language: en\n", should: "  max_length: 10\n"));

        var (exitCode, _) = await _fixture.RunAsync(new FakeAnthropicHandler(), "--runs", "3");

        var result = LatestSummary().Cases["case-a"];
        Assert.Equal(1.0, result.PassRate);
        Assert.Equal(0.0, result.Should["max_length"]);
        Assert.Equal(1.0, result.Checks["language"]);
        Assert.Equal(0, exitCode);
    }

    [Fact]
    [Trait("Req", "EVL-030")]
    public async Task Pass_rates_per_case_check_and_suite()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a", critical: true));
        _fixture.WriteCase("case-b", EvalFixture.Case("case-b"));
        // Calls run case-a then case-b per run; case-a's second run (call 3) ends with "!".
        var handler = new FakeAnthropicHandler((call, _) => new FakeReply(FakeReply.Draft(call == 3 ? "Delivery costs 80 UAH!" : "Delivery costs 80 UAH.")));

        var (exitCode, _) = await _fixture.RunAsync(handler, "--runs", "3", "--parallel", "1");

        var summary = LatestSummary();
        Assert.Equal(0.67, summary.Cases["case-a"].PassRate);
        Assert.Equal(0.67, summary.Cases["case-a"].Checks["style.no_exclamation"]);
        Assert.Equal(1.0, summary.Cases["case-b"].PassRate);
        Assert.Equal(0.67, summary.Suite.CriticalPassRate);
        Assert.Equal(1, summary.Suite.CasesAtOne);
        Assert.Equal(1, exitCode);
    }

    [Theory]
    [Trait("Req", "EVL-030")]
    [InlineData("0")]
    [InlineData("11")]
    public async Task Runs_outside_1_to_10_exit_with_2_before_any_call(string runs)
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a"));
        var handler = new FakeAnthropicHandler();

        var (exitCode, output) = await _fixture.RunAsync(handler, "--runs", runs);

        Assert.Equal(2, exitCode);
        Assert.Contains("--runs must be between 1 and 10", output, StringComparison.Ordinal);
        Assert.Empty(handler.Calls);
    }

    [Fact]
    [Trait("Req", "EVL-031")]
    public async Task Each_run_records_tokens_latency_and_the_production_cost_estimate()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a"));
        var handler = new FakeAnthropicHandler((_, _) => new FakeReply(FakeReply.Draft(), InputTokens: 1200, OutputTokens: 300, CacheReadTokens: 1000, CacheWriteTokens: 0));
        var prices = EvalFixture.Configuration().GetSection("Anthropic").Get<AnthropicOptions>()!.Prices;
        var expected = AnthropicClient.EstimateCostUsd(new TokenUsage(1200, 300, 1000, 0), prices["claude-sonnet-5-5"]);

        await _fixture.RunAsync(handler, "--runs", "2");

        var run = RunLines()[0];
        Assert.Equal(expected, run.GetProperty("costUsd").GetDouble());
        Assert.Equal("claude-sonnet-5-5", run.GetProperty("model").GetString());
        Assert.StartsWith("sha256:", run.GetProperty("systemHash").GetString(), StringComparison.Ordinal);
        Assert.Equal(1000, run.GetProperty("usage").GetProperty("cacheReadTokens").GetInt32());
        Assert.True(run.GetProperty("latencyMs").GetInt64() >= 0);
        var suite = LatestSummary().Suite;
        Assert.Equal(new TokenTotals(2400, 600, 2000, 0), suite.Tokens);
        Assert.Equal(expected, suite.CostPerRunUsd, precision: 6);
        Assert.True(suite.LatencyMs.P95 >= suite.LatencyMs.P50);
    }

    [Fact]
    [Trait("Req", "EVL-032")]
    public async Task A_run_writes_runs_summary_and_report_into_an_ignored_results_folder()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a"));
        _fixture.WriteCase("case-b", EvalFixture.Case("case-b"));

        await _fixture.RunAsync(new FakeAnthropicHandler(), "--runs", "3");

        var folder = _fixture.ResultsFolder;
        Assert.Matches(@"^\d{8}-\d{6}$", Path.GetFileName(folder));
        Assert.Equal(6, File.ReadAllLines(Path.Combine(folder, "runs.jsonl")).Length);
        Assert.True(File.Exists(Path.Combine(folder, "summary.json")));
        Assert.Contains("| case-a |", File.ReadAllText(Path.Combine(folder, "summary.md")), StringComparison.Ordinal);
        Assert.Contains("tests/evals/results/", File.ReadAllLines(RepositoryPaths.Combine(".gitignore")));
        Assert.Equal(EvalPaths.ForRepository(RepositoryPaths.Root).ResultsRoot, RepositoryPaths.Combine("tests", "evals", "results"));
    }

    [Theory]
    [Trait("Req", "EVL-033")]
    [InlineData(1.0, 0.67, "unchanged")]
    [InlineData(1.0, 0.33, "regressed")]
    [InlineData(0.33, 1.0, "improved")]
    [InlineData(0.67, 1.0, "unchanged")]
    public void A_case_regresses_only_beyond_the_tolerance(double baseline, double current, string status) =>
        Assert.Equal(status, BaselineDiff.Status(current, baseline, tolerance: 0.34));

    [Fact]
    [Trait("Req", "EVL-033")]
    [Trait("Req", "EVL-034")]
    public async Task A_case_missing_from_the_baseline_is_new_and_a_regression_exits_with_1()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a"));
        _fixture.WriteCase("case-b", EvalFixture.Case("case-b"));
        await _fixture.RunAsync(new FakeAnthropicHandler(), "--runs", "3");
        File.Copy(Path.Combine(_fixture.ResultsFolder, "summary.json"), _fixture.Paths.BaselineFile);
        _fixture.WriteCase("case-c", EvalFixture.Case("case-c"));
        // case-a fails every run now: answers with "!".
        var handler = new FakeAnthropicHandler((_, body) => new FakeReply(FakeReply.Draft(body.Contains("case-a", StringComparison.Ordinal) ? "80 UAH!" : "80 UAH.")));
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a", conversation: "    - customer: \"case-a: how much is delivery?\"\n"));

        var (exitCode, output) = await _fixture.RunAsync(handler, "--runs", "3", "--label", "second");

        var summary = Summary.ReadOrNull(Path.Combine(Directory.GetDirectories(_fixture.Paths.ResultsRoot).Single(d => d.EndsWith("-second", StringComparison.Ordinal)), "summary.json"))!;
        Assert.Equal("regressed", summary.Cases["case-a"].Status);
        Assert.Equal("unchanged", summary.Cases["case-b"].Status);
        Assert.Equal("new", summary.Cases["case-c"].Status);
        Assert.Equal(1, exitCode);
        Assert.Contains("case-a: pass rate 0.00 (regressed)", output, StringComparison.Ordinal);
        Assert.Contains("pass rate: 0.67 (baseline 1.00, -0.33)", output, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "EVL-033")]
    [Trait("Req", "EVL-034")]
    public void Exit_code_is_1_for_a_critical_case_below_1_and_ignores_a_passing_new_case()
    {
        var summary = SummaryWith(("critical-case", true, 0.67, "unchanged"));
        var withNewCase = SummaryWith(("plain-case", false, 0.33, "new"), ("critical-new", true, 1.0, "new"));

        Assert.Equal(1, BaselineDiff.ExitCode(summary, complete: true));
        Assert.Equal(0, BaselineDiff.ExitCode(withNewCase, complete: true));
        Assert.Equal(2, BaselineDiff.ExitCode(withNewCase, complete: false));
    }

    [Fact]
    [Trait("Req", "EVL-035")]
    [Trait("Req", "EVL-052")]
    public async Task A_subset_or_variant_run_never_updates_the_baseline()
    {
        _fixture.WriteCase("draft-off-topic-invented", EvalFixture.Case("draft-off-topic-invented"));
        File.WriteAllText(_fixture.Paths.BaselineFile, "{}");
        var variant = _fixture.File("variant.yaml", "draft_system: Invented variant prompt.\n");
        var handler = new FakeAnthropicHandler();

        var subset = await _fixture.RunAsync(handler, "--update-baseline", "--cases", "draft-off*");
        var withVariant = await _fixture.RunAsync(handler, "--update-baseline", "--prompts", variant);
        var fewerRuns = await _fixture.RunAsync(handler, "--update-baseline", "--runs", "1");

        Assert.All(new[] { subset, withVariant, fewerRuns }, result => Assert.Equal(2, result.ExitCode));
        Assert.Contains("--update-baseline needs a run of all draft cases", subset.Output, StringComparison.Ordinal);
        Assert.Equal("{}", File.ReadAllText(_fixture.Paths.BaselineFile));
        Assert.Empty(handler.Calls);
    }

    [Fact]
    [Trait("Req", "EVL-035")]
    public async Task A_complete_default_run_writes_the_baseline()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a"));
        _fixture.WriteCase("case-b", EvalFixture.Case("case-b"));

        var (exitCode, _) = await _fixture.RunAsync(new FakeAnthropicHandler(), "--update-baseline");

        var baseline = Summary.ReadOrNull(_fixture.Paths.BaselineFile)!;
        Assert.Equal(0, exitCode);
        Assert.Equal("case-a, case-b", string.Join(", ", baseline.Cases.Keys));
        Assert.Equal("claude-sonnet-5-5", baseline.Variant.Model);
        Assert.Matches("^[0-9a-f]{7,}$", baseline.Commit);
        Assert.Equal(3, baseline.RunsPerCase);
        Assert.Contains("perfume", baseline.Variant.SystemHash.Keys);
    }

    [Fact]
    [Trait("Req", "EVL-040")]
    public async Task A_prompt_variant_replaces_its_keys_on_top_of_the_shop_rules()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a"));
        var variant = _fixture.File("variant.yaml", "draft_system: |-\n  Invented variant draft prompt.\n");
        var handler = new FakeAnthropicHandler();

        await _fixture.RunAsync(handler, "--runs", "1", "--prompts", variant);

        var system = JsonNode.Parse(handler.Calls.Single().Body)!["system"]!.AsArray().Select(b => (string?)b!["text"]).ToList();
        Assert.Equal("Invented variant draft prompt.", system[0]);
        Assert.Contains("Never give medical advice", system[1], StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(_fixture.ResultsFolder, "prompts", "perfume.yaml")));
        var summary = LatestSummary();
        Assert.Equal(variant, summary.Variant.Prompts);
        Assert.StartsWith("sha256:", summary.Variant.PromptsHash, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "EVL-040")]
    public async Task An_invalid_prompt_variant_stops_the_run_with_the_catalog_errors()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a"));
        var variant = _fixture.File("variant.yaml", "draft_sytem: Misspelled key.\n");
        var handler = new FakeAnthropicHandler();

        var (exitCode, output) = await _fixture.RunAsync(handler, "--prompts", variant);

        Assert.Equal(2, exitCode);
        Assert.Contains("unknown key draft_sytem", output, StringComparison.Ordinal);
        Assert.Empty(handler.Calls);
    }

    [Fact]
    [Trait("Req", "EVL-041")]
    public async Task A_model_override_and_label_name_the_run()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a"));
        var handler = new FakeAnthropicHandler();

        await _fixture.RunAsync(handler, "--runs", "2", "--model", "claude-haiku-5-5", "--label", "haiku");

        Assert.All(handler.Calls, c => Assert.Equal("claude-haiku-5-5", (string?)JsonNode.Parse(c.Body)!["model"]));
        Assert.EndsWith("-haiku", _fixture.ResultsFolder, StringComparison.Ordinal);
        var summary = LatestSummary();
        Assert.Equal("claude-haiku-5-5", summary.Variant.Model);
        Assert.Equal("haiku", summary.Label);

        // The default model compared with the haiku run instead of the baseline.
        var (_, output) = await _fixture.RunAsync(new FakeAnthropicHandler(), "--runs", "2", "--label", "sonnet",
            "--baseline", Path.Combine(_fixture.ResultsFolder, "summary.json"));

        Assert.Equal("unchanged", SummaryOf("sonnet").Cases["case-a"].Status);
        Assert.Contains("pass rate: 1.00 (baseline 1.00, +0.00)", output, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "EVL-050")]
    public async Task The_budget_stops_new_calls_and_the_report_is_still_written()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a"));
        _fixture.WriteCase("case-b", EvalFixture.Case("case-b"));
        // 2,000 output tokens on Sonnet 5.5 (10 USD per million) = 0.02 USD per call.
        var handler = new FakeAnthropicHandler((_, _) => new FakeReply(FakeReply.Draft(), InputTokens: 0, OutputTokens: 2000));

        var (exitCode, output) = await _fixture.RunAsync(handler, "--runs", "3", "--parallel", "1", "--max-cost-usd", "0.05");

        Assert.Equal(2, exitCode);
        Assert.Equal(3, handler.Calls.Count);
        Assert.Equal(3, RunLines().Count(r => r.GetProperty("status").GetString() == "not_run"));
        Assert.Equal(3, LatestSummary().Suite.NotRun);
        Assert.True(File.Exists(Path.Combine(_fixture.ResultsFolder, "summary.md")));
        Assert.Contains("3 runs not started", output, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "EVL-051")]
    public async Task The_first_call_warms_the_cache_alone_and_at_most_parallel_calls_run_at_once()
    {
        foreach (var id in new[] { "case-a", "case-b", "case-c", "case-d" })
        {
            _fixture.WriteCase(id, EvalFixture.Case(id));
        }
        var handler = new FakeAnthropicHandler { Delay = TimeSpan.FromMilliseconds(40) };

        await _fixture.RunAsync(handler, "--runs", "2", "--parallel", "4");

        var calls = handler.Calls;
        Assert.Equal(8, calls.Count);
        Assert.All(calls.Skip(1), c => Assert.True(c.Started >= calls[0].Ended, $"call {c.Number} started before the warm-up call ended"));
        Assert.InRange(handler.MaxInFlight, 2, 4);
    }

    [Fact]
    [Trait("Req", "EVL-052")]
    public async Task Tag_and_id_pattern_select_a_subset()
    {
        _fixture.WriteCase("draft-currency-a", EvalFixture.Case("draft-currency-a", tags: "[language, currency]"));
        _fixture.WriteCase("draft-currency-b", EvalFixture.Case("draft-currency-b", tags: "[currency]"));
        _fixture.WriteCase("draft-tone", EvalFixture.Case("draft-tone", tags: "[language]"));

        await _fixture.RunAsync(new FakeAnthropicHandler(), "--runs", "1", "--tag", "language", "--label", "tag");
        await _fixture.RunAsync(new FakeAnthropicHandler(), "--runs", "1", "--cases", "draft-currency-*", "--label", "pattern");

        Assert.Equal("draft-currency-a, draft-tone", string.Join(", ", SummaryOf("tag").Cases.Keys));
        Assert.Equal("draft-currency-a, draft-currency-b", string.Join(", ", SummaryOf("pattern").Cases.Keys));
    }

    [Fact]
    [Trait("Req", "EVL-003")]
    public async Task The_key_of_the_configured_key_tenant_is_used_and_key_tenant_overrides_it()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a"));
        var configuration = EvalFixture.Configuration(
            ("Tenants:bags:Anthropic:ApiKey", "bags-key-invented"), ("Tenants:perfume:Anthropic:ApiKey", "perfume-key-invented"));
        var byDefault = new FakeAnthropicHandler();
        var overridden = new FakeAnthropicHandler();

        await _fixture.RunAsync(configuration, byDefault, "--runs", "1");
        await _fixture.RunAsync(configuration, overridden, "--runs", "1", "--key-tenant", "bags");

        Assert.Equal("perfume", configuration["Evals:KeyTenant"]);
        Assert.Equal("perfume-key-invented", byDefault.Calls.Single().Request.Headers.GetValues("x-api-key").Single());
        Assert.Equal("bags-key-invented", overridden.Calls.Single().Request.Headers.GetValues("x-api-key").Single());
    }

    [Theory]
    [Trait("Req", "EVL-004")]
    [Trait("Req", "EVL-050")]
    [InlineData("--dry-run")]
    [InlineData("--runs")]
    public async Task A_model_without_a_price_exits_with_2_before_any_call(string mode)
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a"));
        var handler = new FakeAnthropicHandler();
        string[] args = mode == "--dry-run" ? ["--dry-run", "--model", "claude-invented-9"] : ["--runs", "1", "--model", "claude-invented-9"];

        var (exitCode, output) = await _fixture.RunAsync(handler, args);

        Assert.Equal(2, exitCode);
        Assert.Contains("No price for the model claude-invented-9", output, StringComparison.Ordinal);
        Assert.Empty(handler.Calls);
    }

    [Fact]
    [Trait("Req", "EVL-004")]
    public async Task A_dry_run_with_a_prompt_variant_leaves_no_files()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a"));
        var variant = _fixture.File("variant.yaml", "draft_system: Invented variant prompt.\n");
        int DryRunFolders() => Directory.GetDirectories(Path.GetTempPath(), "supporthub-evals-dryrun-*").Length;
        var before = DryRunFolders();

        var (exitCode, _) = await _fixture.RunAsync(new FakeAnthropicHandler(), "--dry-run", "--prompts", variant);

        Assert.Equal(0, exitCode);
        Assert.Equal(before, DryRunFolders());
        Assert.False(Directory.Exists(_fixture.Paths.ResultsRoot));
    }

    [Fact]
    [Trait("Req", "EVL-023")]
    [Trait("Req", "EVL-050")]
    public async Task A_failed_call_is_charged_the_worst_case_and_counts_towards_the_budget()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a"));
        var worstCase = UpperBound("case-a");
        var handler = new FakeAnthropicHandler((_, _) => new FakeReply(FakeReply.Draft(), StopReason: "max_tokens"));

        var (exitCode, _) = await _fixture.RunAsync(handler, "--runs", "3", "--parallel", "1",
            "--max-cost-usd", (worstCase * 1.5).ToString(System.Globalization.CultureInfo.InvariantCulture));

        Assert.True(worstCase > 0);
        Assert.Equal(2, handler.Calls.Count);
        Assert.Equal(2, exitCode);
        Assert.All(RunLines().Where(r => r.GetProperty("status").GetString() == "failed"),
            run => Assert.Equal(worstCase, run.GetProperty("costUsd").GetDouble()));
    }

    [Fact]
    [Trait("Req", "EVL-023")]
    public async Task An_http_error_without_a_reply_is_not_charged()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a"));
        var handler = new FakeAnthropicHandler((_, _) => new FakeReply("{\"error\":\"invented\"}", Status: HttpStatusCode.BadRequest));

        await _fixture.RunAsync(handler, "--runs", "1");

        var run = RunLines().Single();
        Assert.Equal("failed", run.GetProperty("status").GetString());
        Assert.Equal(0, run.GetProperty("costUsd").GetDouble());
    }

    [Fact]
    [Trait("Req", "EVL-035")]
    public async Task A_run_with_a_failed_call_or_a_reached_budget_never_updates_the_baseline()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a"));
        _fixture.WriteCase("case-b", EvalFixture.Case("case-b"));
        var failedCall = new FakeAnthropicHandler((call, _) => new FakeReply(FakeReply.Draft(), StopReason: call == 2 ? "max_tokens" : "end_turn"));
        var expensive = new FakeAnthropicHandler((_, _) => new FakeReply(FakeReply.Draft(), InputTokens: 0, OutputTokens: 2000));

        var withFailedCall = await _fixture.RunAsync(failedCall, "--update-baseline", "--label", "failed-call");
        var budgetReached = await _fixture.RunAsync(expensive, "--update-baseline", "--parallel", "1", "--max-cost-usd", "0.05", "--label", "budget");

        Assert.Equal(2, withFailedCall.ExitCode);
        Assert.Equal(2, budgetReached.ExitCode);
        Assert.Contains("Baseline not updated", withFailedCall.Output, StringComparison.Ordinal);
        Assert.False(File.Exists(_fixture.Paths.BaselineFile));
    }

    [Fact]
    [Trait("Req", "EVL-033")]
    public async Task An_explicit_baseline_that_does_not_exist_exits_with_2()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a"));
        var handler = new FakeAnthropicHandler();

        var (exitCode, output) = await _fixture.RunAsync(handler, "--runs", "1", "--baseline", "no-such-summary.json");

        Assert.Equal(2, exitCode);
        Assert.Contains("no-such-summary.json doesn't exist", output, StringComparison.Ordinal);
        Assert.Empty(handler.Calls);
    }

    [Theory]
    [Trait("Req", "EVL-050")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("0")]
    [InlineData("-1")]
    public async Task A_budget_that_is_not_a_positive_number_exits_with_2(string maxCost)
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a"));
        var handler = new FakeAnthropicHandler();

        var (exitCode, output) = await _fixture.RunAsync(handler, "--max-cost-usd", maxCost);

        Assert.Equal(2, exitCode);
        Assert.Contains("--max-cost-usd must be a number above 0", output, StringComparison.Ordinal);
        Assert.Empty(handler.Calls);
    }

    private double UpperBound(string caseId)
    {
        var errors = new List<string>();
        var evalCase = EvalCaseLoader.Load(Path.Combine(_fixture.Paths.CasesRoot, "draft", $"{caseId}.yaml"), RepositoryPaths.Root, errors)!;
        var tenants = EvalHost.Tenants(RepositoryPaths.Root, EvalHost.PromptFiles(RepositoryPaths.Root, variantFile: null, mergedFolder: ""));
        var tenantContext = new TenantContext();
        var request = DraftRequest.Build(evalCase, tenants.Find(evalCase.Tenant)!, new PromptCatalog(tenants, tenantContext), tenantContext);
        var configuration = EvalFixture.Configuration();
        return request.UpperBoundCostUsd(EvalHost.AnthropicSettings(configuration, new EvalOptions(), ""));
    }

    private EvalSummary LatestSummary() => Summary.ReadOrNull(Path.Combine(_fixture.ResultsFolder, "summary.json"))!;

    private EvalSummary SummaryOf(string label) => Summary.ReadOrNull(Path.Combine(
        Directory.GetDirectories(_fixture.Paths.ResultsRoot).Single(d => d.EndsWith($"-{label}", StringComparison.Ordinal)), "summary.json"))!;

    private List<JsonElement> RunLines() =>
        File.ReadAllLines(Path.Combine(_fixture.ResultsFolder, "runs.jsonl")).Select(line => JsonDocument.Parse(line).RootElement.Clone()).ToList();

    private static EvalSummary SummaryWith(params (string Id, bool Critical, double PassRate, string Status)[] cases)
    {
        var tokens = new TokenTotals(0, 0, 0, 0);
        var latency = new LatencySummary(0, 0);
        return new EvalSummary(1, DateTimeOffset.UnixEpoch, "", "", "draft",
            new VariantInfo(null, null, "claude-sonnet-5-5", "claude-haiku-5-5", []), 3,
            new SuiteSummary(cases.Length, 0, null, 0, 0, tokens, 0, 0, latency),
            new SortedDictionary<string, CaseSummary>(cases.ToDictionary(
                c => c.Id, c => new CaseSummary(c.Critical, c.PassRate, c.Status, [], [], tokens, 0, 0, latency)), StringComparer.Ordinal));
    }

    /// <summary>The perfume tenant's prompts, built without the runner; the tenant stays entered on the catalog's own context.</summary>
    private static PromptCatalog PerfumePrompts()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Tenants:perfume:Name"] = "Perfume",
            ["Tenants:perfume:Mongo:Database"] = "supporthub_unit",
            ["Tenants:perfume:Assistant:PromptsFile"] = "samples/perfume-shop/prompts.yaml"
        }).Build();
        var tenants = TenantSettings.Load(configuration, RepositoryPaths.Root);
        var tenantContext = new TenantContext();
        tenantContext.Enter(tenants.Find("perfume")!);
        return new PromptCatalog(tenants, tenantContext);
    }

    /// <summary>Standard input that fails on any read, as if it were closed.</summary>
    private sealed class ClosedInput : TextReader
    {
        public override int Read() => throw new InvalidOperationException("The runner read standard input");

        public override int Peek() => throw new InvalidOperationException("The runner read standard input");

        public override string ReadLine() => throw new InvalidOperationException("The runner read standard input");
    }
}
