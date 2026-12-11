using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using SupportHub.Common.Tenancy;
using SupportHub.Core.Ai;
using SupportHub.Core.Configuration;
using SupportHub.Evals;
using SupportHub.Evals.Cases;
using SupportHub.Evals.Grading;
using SupportHub.Evals.Reporting;
using SupportHub.Evals.Running;

namespace SupportHub.UnitTests.Evals;

/// <summary>One answer of the fake Anthropic API: the draft JSON as the model's text output, a stop reason and usage.</summary>
internal sealed record FakeReply(string DraftJson, string StopReason = "end_turn", int InputTokens = 1000, int OutputTokens = 200, int CacheReadTokens = 0, int CacheWriteTokens = 0, HttpStatusCode Status = HttpStatusCode.OK)
{
    public static string Draft(
        string answer = "Delivery to a Nova Poshta branch costs 80 UAH.", int[]? sourceIds = null, bool needsHuman = false,
        double confidence = 0.9, string language = "en", string reason = "", string uncovered = "") =>
        JsonSerializer.Serialize(new { answer, source_ids = sourceIds ?? [1], confidence, needs_human = needsHuman, reason, language, uncovered });
}

internal sealed record CapturedCall(int Number, HttpRequestMessage Request, string Body, long Started, long Ended);

/// <summary>Stands in for <c>api.anthropic.com</c>: answers every Messages API call and records it; nothing leaves the process.</summary>
internal sealed class FakeAnthropicHandler(Func<int, string, FakeReply> reply) : HttpMessageHandler
{
    private readonly ConcurrentBag<CapturedCall> _calls = [];
    private int _count;
    private int _inFlight;
    private int _maxInFlight;

    public FakeAnthropicHandler() : this((_, _) => new FakeReply(FakeReply.Draft()))
    {
    }

    public TimeSpan Delay { get; init; }

    public IReadOnlyList<CapturedCall> Calls => [.. _calls.OrderBy(c => c.Number)];

    public int MaxInFlight => _maxInFlight;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var number = Interlocked.Increment(ref _count);
        var inFlight = Interlocked.Increment(ref _inFlight);
        lock (_calls)
        {
            _maxInFlight = Math.Max(_maxInFlight, inFlight);
        }
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        if (Delay > TimeSpan.Zero)
        {
            await Task.Delay(Delay, cancellationToken);
        }
        var answer = reply(number, body);
        Interlocked.Decrement(ref _inFlight);
        _calls.Add(new CapturedCall(number, request, body, started, Stopwatch.GetTimestamp()));

        var json = JsonSerializer.Serialize(new
        {
            content = new[] { new { type = "text", text = answer.DraftJson } },
            stop_reason = answer.StopReason,
            usage = new
            {
                input_tokens = answer.InputTokens,
                output_tokens = answer.OutputTokens,
                cache_read_input_tokens = answer.CacheReadTokens,
                cache_creation_input_tokens = answer.CacheWriteTokens
            }
        });
        return new HttpResponseMessage(answer.Status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}

/// <summary>Cases, results and baseline in a temp folder; the runner's settings file plus test values as configuration (never user secrets).</summary>
internal sealed class EvalFixture : IDisposable
{
    public const string TestKey = "test-key-invented";

    private readonly string _root = Directory.CreateTempSubdirectory("supporthub-evals-").FullName;

    public EvalFixture()
    {
        Paths = new EvalPaths(RepositoryPaths.Root, Path.Combine(_root, "cases"), Path.Combine(_root, "results"), Path.Combine(_root, "baseline.json"));
        Directory.CreateDirectory(Path.Combine(Paths.CasesRoot, "draft"));
    }

    public EvalPaths Paths { get; }

    public TimeProvider Clock { get; set; } = TimeProvider.System;

    public static string SettingsFile => RepositoryPaths.Combine("tests", "evals", "SupportHub.Evals", "appsettings.yaml");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    public string File(string name, string content)
    {
        var path = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, content);
        return path;
    }

    public string WriteCase(string id, string yaml, string folder = "draft") => File(Path.Combine("cases", folder, $"{id}.yaml"), yaml);

    /// <summary>A valid draft case with one customer message and two sources.</summary>
    public static string Case(
        string id, string checks = "  language: en\n", string? should = null, bool critical = false, string tags = "[delivery]", string tenant = "perfume",
        string conversation = "    - customer: \"How much is delivery to a branch?\"\n",
        string sources = "    - title: Shipping and delivery\n      heading: [Delivery options and prices]\n      text: \"Nova Poshta branch: 80 UAH.\"\n    - title: Payment\n      text: \"Cash on delivery is available.\"\n",
        string rates = " []\n", string[]? judge = null, string? goldenTc = null, string goldenAnswer = "Delivery to a branch costs 80 UAH.") =>
        $"schema: 1\nid: {id}\nstage: draft\ntitle: Invented case {id}\nreqs: [AST-001]\ntenant: {tenant}\ncritical: {(critical ? "true" : "false")}\ntags: {tags}\n"
        + (goldenTc is null ? "" : $"golden:\n  tc: {goldenTc}\n  answer: \"{goldenAnswer}\"\n  uploads: []\n")
        + $"input:\n  conversation:\n{conversation}  sources:{(sources.Length == 0 ? " []\n" : "\n" + sources)}  exchange_rates:{rates}"
        + $"checks:\n{checks}" + (should is null ? "" : $"should:\n{should}")
        + (judge is null or [] ? "judge: []\n" : "judge:\n" + string.Concat(judge.Select(r => $"  - rubric: {r}\n    expect: \"Invented expectation for {r}.\"\n")));

    /// <summary>Copies the committed judge rubric next to the temp cases, as <c>--judge</c> and judge items need it.</summary>
    public void UseRubric() =>
        System.IO.File.Copy(RepositoryPaths.Combine("test-cases", "eval-cases", "judge-rubric.yaml"), Paths.RubricFile, overwrite: true);

    public JudgeRubric Rubric()
    {
        var errors = new List<string>();
        return JudgeRubric.Load(Paths.RubricFile, errors) ?? throw new InvalidOperationException(string.Join("; ", errors));
    }

    /// <summary>A <c>judge-calibration.json</c> next to the temp baseline that trusts <paramref name="trusted"/>.</summary>
    public void WriteCalibration(string model, string rubricHash, params string[] trusted)
    {
        var calibration = new CalibrationFile(1, DateTimeOffset.UnixEpoch, model, rubricHash, new CalibrationSettings(), new CalibrationStats(40, 0.95, 0.9, 0),
            new SortedDictionary<string, CriterionCalibration>(trusted.ToDictionary(t => t, _ => new CriterionCalibration(40, 0.95, 0.9, 0, Trusted: true)), StringComparer.Ordinal));
        System.IO.File.WriteAllText(Paths.CalibrationFile, JsonSerializer.Serialize(calibration, Summary.Json));
    }

    /// <summary>The draft request the runner builds for a temp case, without a prompt variant.</summary>
    public DraftRequest Request(string caseId, string folder = "draft")
    {
        var errors = new List<string>();
        var evalCase = EvalCaseLoader.Load(Path.Combine(Paths.CasesRoot, folder, $"{caseId}.yaml"), RepositoryPaths.Root, errors)
                       ?? throw new InvalidOperationException(string.Join("; ", errors));
        var tenants = EvalHost.Tenants(RepositoryPaths.Root, EvalHost.PromptFiles(RepositoryPaths.Root, variantFile: null, mergedFolder: ""));
        var tenantContext = new TenantContext();
        return DraftRequest.Build(evalCase, tenants.Find(evalCase.Tenant)!, new PromptCatalog(tenants, tenantContext), tenantContext);
    }

    public static IConfiguration Configuration(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder()
            .AddYamlFile(SettingsFile)
            .AddInMemoryCollection(values.Select(v => KeyValuePair.Create(v.Key, v.Value)))
            .Build();

    public Task<(int ExitCode, string Output)> RunAsync(FakeAnthropicHandler handler, params string[] args) =>
        RunAsync(Configuration(("Anthropic:ApiKey", TestKey)), handler, args);

    public async Task<(int ExitCode, string Output)> RunAsync(IConfiguration configuration, FakeAnthropicHandler handler, params string[] args)
    {
        using var output = new StringWriter();
        var exitCode = await Program.RunAsync(args, new EvalEnvironment(configuration, Paths, output, handler) { Clock = Clock }, TestContext.Current.CancellationToken);
        return (exitCode, output.ToString());
    }

    /// <summary>The folder of the only run so far.</summary>
    public string ResultsFolder => Directory.GetDirectories(Paths.ResultsRoot).Single();
}
