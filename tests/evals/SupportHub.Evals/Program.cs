using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SupportHub.Common.Tenancy;
using SupportHub.Core.Ai;
using SupportHub.Evals.Cases;
using SupportHub.Evals.Grading;
using SupportHub.Evals.Reporting;
using SupportHub.Evals.Running;

namespace SupportHub.Evals;

/// <param name="Handler">Replaces the network for the Anthropic client; unit tests pass a fake.</param>
internal sealed record EvalEnvironment(IConfiguration Configuration, EvalPaths Paths, TextWriter Output, HttpMessageHandler? Handler = null)
{
    public TimeProvider Clock { get; init; } = TimeProvider.System;
}

/// <summary>
/// <c>dotnet run --project tests/evals/SupportHub.Evals -- [options]</c>. Non-interactive (EVL-005): options on the command
/// line, results in files, outcome in the exit code: 0 pass, 1 quality failure, 2 could not complete (EVL-034).
/// </summary>
internal static class Program
{
    public static Task<int> Main(string[] args) =>
        RunAsync(args, new EvalEnvironment(EvalHost.LoadConfiguration(), EvalPaths.ForRepository(EvalPaths.FindRepositoryRoot()), Console.Out),
            CancellationToken.None);

    public static async Task<int> RunAsync(IReadOnlyList<string> args, EvalEnvironment environment, CancellationToken cancellationToken)
    {
        var (configuration, paths, output, _) = environment;
        var errors = new List<string>();
        var settings = configuration.GetSection(EvalSettings.SectionName).Get<EvalSettings>() ?? new EvalSettings();
        var options = EvalOptions.Parse(args, settings, errors);
        if (options.UpdateBaseline && (options.IsSubset || options.IsVariant || options.Runs < settings.Runs))
        {
            // EVL-035, EVL-052: checked before any call, so a refused update costs nothing.
            errors.Add($"--update-baseline needs a run of all {options.Stage} cases with the default prompts and models and at least {settings.Runs} runs");
        }
        if (errors.Count > 0)
        {
            return Fail(output, errors);
        }
        if (options.ImportLabels is not null)
        {
            return ImportLabels(options.ImportLabels, paths, environment.Clock, output);
        }
        if (options.SignOff is not null)
        {
            return SignOff(options.SignOff, output);
        }
        if (Prepare(options, settings, environment, errors) is not { } setup)
        {
            return Fail(output, errors);
        }
        if (options.Calibrate)
        {
            return await CalibrateAsync(setup, environment, cancellationToken);
        }
        if (PlanRun(setup, environment, errors) is not { } plan)
        {
            return Fail(output, errors);
        }

        using var services = EvalHost.Services(configuration, plan.Anthropic, environment.Handler);
        var client = services.GetRequiredService<AnthropicClient>();
        var judge = setup.Rubric is null ? null : Judge(client, settings, plan.Anthropic, setup.Rubric);
        if (options.DryRun)
        {
            output.WriteLine(DryRunEstimate(plan, judge));
            return BaselineDiff.Passed;
        }

        var runner = new EvalRunner(client, plan.Anthropic, environment.Clock, judge, setup.Trust?.Trusted);
        output.WriteLine($"Running {plan.Cases.Count} cases x {options.Runs} runs on {plan.Anthropic.Model}{(judge is null ? "" : $", judged by {judge.Model}")}...");
        var outcome = await runner.RunAsync(plan.Requests, options.Runs, options.Parallel, options.MaxCostUsd, cancellationToken);

        var summary = BaselineDiff.Apply(
            Summary.Build(plan.Cases, outcome.Runs, options.Runs, environment.Clock.GetUtcNow(), GitCommit(paths.RepositoryRoot),
                options.Label, await VariantAsync(plan, judge, cancellationToken)),
            plan.Baseline,
            options.Tolerance);
        // EVL-035, EVL-062: a judge call that failed after the client's retries leaves the run not completed.
        var judgeFailures = outcome.Runs.Count(r => r.Judge?.Error is not null);
        var exitCode = BaselineDiff.ExitCode(summary, complete: !outcome.BudgetReached && judgeFailures == 0);
        await WriteResultsAsync(output, plan, outcome, summary, exitCode, judge, cancellationToken);
        Report(output, plan, outcome, summary, exitCode, judgeFailures);

        if (options.UpdateBaseline)
        {
            exitCode = UpdateBaseline(output, paths.BaselineFile, outcome, summary, exitCode, judgeFailures);
        }
        if (options.Archive)
        {
            Archive(output, plan, paths, environment.Clock, exitCode);
        }
        return exitCode;
    }

    /// <summary>What every run and --calibrate need, checked before the first model call.</summary>
    private sealed record Setup(
        EvalOptions Options,
        EvalSettings Settings,
        IReadOnlyList<EvalCase> AllCases,
        AnthropicOptions Anthropic,
        JudgeRubric? Rubric,
        JudgeTrust? Trust);

    /// <summary>Everything a run needs, checked before the first model call.</summary>
    private sealed record Plan(
        Setup Setup,
        List<EvalCase> Cases,
        List<DraftRequest> Requests,
        EvalSummary? Baseline,
        string RunFolder)
    {
        public EvalOptions Options => Setup.Options;

        public AnthropicOptions Anthropic => Setup.Anthropic;
    }

    /// <returns>The key, cases, model settings and judge rubric and trust, or null with the reasons in <paramref name="errors"/>.</returns>
    private static Setup? Prepare(EvalOptions options, EvalSettings settings, EvalEnvironment environment, List<string> errors)
    {
        var (configuration, paths, _, _) = environment;
        var apiKey = options.DryRun ? "" : EvalHost.ResolveApiKey(configuration, options.KeyTenant ?? settings.KeyTenant);
        if (apiKey is null)
        {
            return Stop<Setup>(errors, EvalHost.MissingKeyMessage);
        }

        var loaded = EvalCaseLoader.LoadAll(paths.CasesRoot, paths.RepositoryRoot);
        if (loaded.Errors.Count > 0)
        {
            return Stop<Setup>(errors, [.. loaded.Errors]);
        }

        var anthropic = EvalHost.AnthropicSettings(configuration, options, apiKey);
        JudgeRubric? rubric = null;
        JudgeTrust? trust = null;
        if (options.Judge || options.Calibrate)
        {
            rubric = JudgeRubric.Load(paths.RubricFile, errors);
            if (rubric is null)
            {
                return null;
            }
            if (!anthropic.Prices.ContainsKey(settings.JudgeModel))
            {
                return Stop<Setup>(errors, $"No price for the judge model {settings.JudgeModel}: add it under Anthropic:Prices in the runner's appsettings.yaml");
            }
            if (!options.Calibrate)
            {
                // Before any call or file: a corrupt calibration file stops the run (exit 2), it doesn't silently untrust.
                trust = JudgeTrust.Load(paths.CalibrationFile, settings.JudgeModel, LlmJudge.HashOf(rubric), settings.Calibration, errors);
                if (trust is null)
                {
                    return null;
                }
            }
        }
        return new Setup(options, settings, loaded.Cases, anthropic, rubric, trust);
    }

    /// <returns>The run to make, or null with the reasons in <paramref name="errors"/>; no API is called and no file is kept.</returns>
    private static Plan? PlanRun(Setup setup, EvalEnvironment environment, List<string> errors)
    {
        var (options, paths, anthropic) = (setup.Options, environment.Paths, setup.Anthropic);
        var cases = EvalCaseLoader.Select(setup.AllCases, options.Stage, options.Cases, options.Tag);
        if (cases.Count == 0)
        {
            return Stop<Plan>(errors, "No cases selected");
        }

        var baselineFile = options.BaselineFile is null ? paths.BaselineFile : Path.GetFullPath(options.BaselineFile);
        if (options.BaselineFile is not null && !File.Exists(baselineFile))
        {
            // Only the default baseline may be missing (before the first --update-baseline).
            return Stop<Plan>(errors, $"Baseline {baselineFile} doesn't exist");
        }
        EvalSummary? baseline;
        try
        {
            baseline = Summary.ReadOrNull(baselineFile);
        }
        catch (JsonException ex)
        {
            return Stop<Plan>(errors, $"Invalid baseline {baselineFile}: {ex.Message}");
        }

        if (!anthropic.Prices.ContainsKey(anthropic.Model))
        {
            // Without a price every cost is 0 and the budget (EVL-050) never stops the run.
            return Stop<Plan>(errors, $"No price for the model {anthropic.Model}: add it under Anthropic:Prices in the runner's appsettings.yaml");
        }

        var runFolder = RunFolder(paths.ResultsRoot, environment.Clock, options.Label);
        var requests = BuildRequests(cases, paths.RepositoryRoot, options, runFolder, errors);
        return requests is null ? null : new Plan(setup, cases, requests, baseline, runFolder);
    }

    private static T? Stop<T>(List<string> errors, params string[] messages) where T : class
    {
        errors.AddRange(messages);
        return null;
    }

    private static int Fail(TextWriter output, IEnumerable<string> errors)
    {
        foreach (var error in errors)
        {
            output.WriteLine(error);
        }
        return BaselineDiff.NotCompleted;
    }

    /// <returns>The requests, or null with the prompt errors in <paramref name="errors"/>.</returns>
    private static List<DraftRequest>? BuildRequests(
        List<EvalCase> cases, string repositoryRoot, EvalOptions options, string runFolder, List<string> errors)
    {
        // A dry run keeps no files: merged variant prompts go to a temp folder that is removed once they are read.
        var mergedPrompts = options.DryRun
            ? Path.Combine(Path.GetTempPath(), $"supporthub-evals-dryrun-{Guid.NewGuid():N}")
            : Path.Combine(runFolder, "prompts");
        try
        {
            var tenantContext = new TenantContext();
            var tenants = EvalHost.Tenants(repositoryRoot, EvalHost.PromptFiles(repositoryRoot, options.PromptsFile, mergedPrompts));
            var prompts = new PromptCatalog(tenants, tenantContext);
            return cases.Select(c => DraftRequest.Build(c, tenants.Find(c.Tenant)!, prompts, tenantContext)).ToList();
        }
        catch (InvalidOperationException ex)
        {
            errors.Add(ex.Message);
            return null;
        }
        finally
        {
            if (options.DryRun && Directory.Exists(mergedPrompts))
            {
                Directory.Delete(mergedPrompts, recursive: true);
            }
        }
    }

    /// <summary>EVL-004: the baseline's mean cost per run, or an upper bound of prompt characters / 3 input and MaxTokens output tokens per call.</summary>
    private static string DryRunEstimate(Plan plan, LlmJudge? judge)
    {
        var (requests, runs, anthropic) = (plan.Requests, plan.Options.Runs, plan.Anthropic);
        var calls = requests.Count * runs;
        var (cost, qualifier, basis) = plan.Baseline is { Suite.CostPerRunUsd: > 0 } baseline
            ? (calls * baseline.Suite.CostPerRunUsd, "about", "the baseline's mean cost per run")
            : (runs * requests.Sum(r => r.UpperBoundCostUsd(anthropic)),
                "at most", "no baseline: prompt characters / 3 input tokens and MaxTokens output tokens per call");
        // EVL-060: one judge call per run of a case with judge items, always estimated by its upper bound.
        var judged = judge is null ? [] : requests.Where(r => r.Case.Judge.Count > 0).ToList();
        var judgeCost = judge is null ? 0 : runs * judged.Sum(r => judge.UpperBoundCostUsd(r.User, r.Case.Judge, r.Case.Golden?.Answer));
        var judgePart = judge is null
            ? ""
            : string.Create(CultureInfo.InvariantCulture,
                $"; plus {judged.Count * runs} judge calls on {judge.Model}, at most {judgeCost:0.00} USD (prompt characters / 3 input tokens and JudgeMaxTokens output tokens per call)");
        var maxCostUsd = plan.Options.MaxCostUsd;
        var budget = cost + judgeCost > maxCostUsd ? $"; the budget of {maxCostUsd.ToString(CultureInfo.InvariantCulture)} USD may stop the run early" : "";
        return string.Create(CultureInfo.InvariantCulture,
            $"Dry run: {requests.Count} cases, {calls} model calls on {anthropic.Model}, estimated cost {qualifier} {cost:0.00} USD ({basis}){judgePart}{budget}. No API was called.");
    }

    private static async Task<VariantInfo> VariantAsync(Plan plan, LlmJudge? judge, CancellationToken cancellationToken)
    {
        var promptsFile = plan.Options.PromptsFile;
        return new VariantInfo(
            promptsFile,
            promptsFile is null ? null : DraftRequest.Hash(await File.ReadAllTextAsync(promptsFile, cancellationToken)),
            plan.Anthropic.Model,
            plan.Anthropic.FastModel,
            new SortedDictionary<string, string>(
                plan.Requests.GroupBy(r => r.Case.Tenant).ToDictionary(g => g.Key, g => g.First().SystemHash), StringComparer.Ordinal))
        {
            JudgeModel = judge?.Model
        };
    }

    private static async Task WriteResultsAsync(
        TextWriter output, Plan plan, RunOutcome outcome, EvalSummary summary, int exitCode, LlmJudge? judge, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(plan.RunFolder);
        await File.WriteAllLinesAsync(Path.Combine(plan.RunFolder, "runs.jsonl"),
            outcome.Runs.Select(r => JsonSerializer.Serialize(r, Summary.JsonLines)), cancellationToken);
        Summary.Write(Path.Combine(plan.RunFolder, "summary.json"), summary);
        var trust = plan.Setup.Trust;
        await File.WriteAllTextAsync(Path.Combine(plan.RunFolder, "summary.md"),
            MarkdownReport.Render(summary, plan.Baseline, outcome.Runs, exitCode, trust?.Status), cancellationToken);
        if (judge is not null)
        {
            var review = ReviewQueue.Select(outcome.Runs, plan.Requests, plan.Options.SampleForReview ?? plan.Setup.Settings.SampleForReview);
            await ReviewQueue.WriteAsync(plan.RunFolder, review, plan.Setup.Rubric!, cancellationToken);
            output.WriteLine($"Judge: {outcome.Runs.Count(r => r.Judge is not null)} calls on {judge.Model}, cost {summary.Suite.JudgeCostUsd.ToString("0.0000", CultureInfo.InvariantCulture)} USD; {trust!.Status}");
            output.WriteLine($"Review queue: {review.Count} items in {ReviewQueue.MarkdownFile}");
        }
        if (plan.Cases.Any(c => c.Golden is not null))
        {
            // EVL-067: a pre-screen for the reviewer; the runner never fills Reviewer or Verdict (EVL-068).
            await File.WriteAllTextAsync(Path.Combine(plan.RunFolder, GoldenRunLog.FileName),
                GoldenRunLog.Render(summary, plan.Cases, outcome.Runs, judge?.Model), cancellationToken);
            output.WriteLine($"Golden run log: {GoldenRunLog.FileName}, for a reviewer to sign off");
            // EVL-069: the same golden cases with full drafts, for the reviewer's sign-off (judge-labeler.html, --sign-off).
            await GoldenReview.WriteAsync(plan.RunFolder, GoldenReview.Build(plan.Cases, plan.Requests, outcome.Runs, summary.RunsPerCase), cancellationToken);
        }
    }

    private static void Report(TextWriter output, Plan plan, RunOutcome outcome, EvalSummary summary, int exitCode, int judgeFailures)
    {
        if (outcome.BudgetReached)
        {
            output.WriteLine($"Budget of {plan.Options.MaxCostUsd.ToString(CultureInfo.InvariantCulture)} USD reached: {summary.Suite.NotRun} runs not started");
        }
        if (judgeFailures > 0)
        {
            output.WriteLine($"Judge call failed in {judgeFailures} runs: the run is not complete; see summary.md");
        }
        foreach (var line in BaselineDiff.SuiteChanges(summary, plan.Baseline))
        {
            output.WriteLine(line);
        }
        foreach (var (id, result) in summary.Cases.Where(c => c.Value.Status == BaselineDiff.Regressed || (c.Value.Critical && c.Value.PassRate < 1.0)))
        {
            output.WriteLine($"{id}: pass rate {result.PassRate.ToString("0.00", CultureInfo.InvariantCulture)} ({(result.Status == BaselineDiff.Regressed ? "regressed" : "critical")})");
        }
        output.WriteLine($"Cost {summary.Suite.CostUsd.ToString("0.0000", CultureInfo.InvariantCulture)} USD; results in {plan.RunFolder}; exit code {exitCode}");
    }

    /// <summary>EVL-035: a baseline only from a complete run in which every draft and judge call returned a result.</summary>
    private static int UpdateBaseline(TextWriter output, string baselineFile, RunOutcome outcome, EvalSummary summary, int exitCode, int judgeFailures)
    {
        if (outcome.BudgetReached || judgeFailures > 0 || outcome.Runs.Any(r => r.Checks.Any(c => c.Name == DraftChecks.Call && !c.Passed)))
        {
            output.WriteLine("Baseline not updated: runs were not started or model or judge calls failed; see summary.md");
            return BaselineDiff.NotCompleted;
        }
        Summary.Write(baselineFile, summary);
        output.WriteLine($"Baseline updated: {baselineFile}");
        return exitCode;
    }

    /// <summary>EVL-036: a quality failure (exit 1) is worth recording; a run that did not complete (exit 2) is not.</summary>
    private static void Archive(TextWriter output, Plan plan, EvalPaths paths, TimeProvider clock, int exitCode)
    {
        if (exitCode == BaselineDiff.NotCompleted)
        {
            output.WriteLine("Not archived: run not completed");
            return;
        }
        var archived = RunArchive.Copy(Path.Combine(plan.RunFolder, "summary.md"), paths.HistoryRoot,
            DateOnly.FromDateTime(clock.GetLocalNow().DateTime), plan.Options.Label);
        output.WriteLine($"Archived: {RepositoryRelative(paths.RepositoryRoot, archived)}");
    }

    /// <summary>The path relative to the repository root with '/', or the full path when it lies outside it.</summary>
    private static string RepositoryRelative(string repositoryRoot, string path)
    {
        var relative = Path.GetRelativePath(repositoryRoot, path);
        return (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative) ? path : relative).Replace('\\', '/');
    }

    private static LlmJudge Judge(AnthropicClient client, EvalSettings settings, AnthropicOptions anthropic, JudgeRubric rubric) =>
        new(client, settings.JudgeModel, settings.JudgeMaxTokens, anthropic.Prices.GetValueOrDefault(settings.JudgeModel), rubric);

    /// <summary>EVL-063: appends the new and corrected labels of a review.jsonl to labels.jsonl; needs no key and makes no call.</summary>
    private static int ImportLabels(string reviewFile, EvalPaths paths, TimeProvider clock, TextWriter output)
    {
        var result = ReviewQueue.Import(Path.GetFullPath(reviewFile), paths.LabelsFile, DateOnly.FromDateTime(clock.GetLocalNow().DateTime));
        if (result.Errors.Count > 0)
        {
            return Fail(output, [.. result.Errors, $"No label imported from {reviewFile}"]);
        }
        output.WriteLine($"Imported {result.Added + result.Updated} labels into {paths.LabelsFile} ({result.Added} added, {result.Updated} updated); {result.Duplicates} were already there, {result.Unlabelled} items have no label");
        return BaselineDiff.Passed;
    }

    /// <summary>EVL-069: copies the reviewer's golden verdicts into the run's golden-run-log.md; needs no key and makes no call.</summary>
    private static int SignOff(string reviewFile, TextWriter output)
    {
        var (signedOff, total, errors) = GoldenReview.SignOff(reviewFile);
        if (errors.Count > 0)
        {
            return Fail(output, [.. errors, $"golden-run-log.md not changed"]);
        }
        output.WriteLine($"Signed off {signedOff} of {total} golden cases in {GoldenRunLog.FileName}; cases without a verdict are left open");
        return BaselineDiff.Passed;
    }

    /// <summary>EVL-064: judges every labelled draft again and writes judge-calibration.json.</summary>
    private static async Task<int> CalibrateAsync(Setup setup, EvalEnvironment environment, CancellationToken cancellationToken)
    {
        var (configuration, paths, output, handler) = environment;
        var (options, settings, anthropic, rubric) = (setup.Options, setup.Settings, setup.Anthropic, setup.Rubric!);
        var labelErrors = new List<string>();
        // EVL-063: a corrected label supersedes the earlier one; only the latest label per item is calibrated.
        var labels = ReviewQueue.Latest(ReviewQueue.ReadLabels(paths.LabelsFile, labelErrors));
        if (labelErrors.Count > 0)
        {
            return Fail(output, [.. labelErrors, "judge-calibration.json not written"]);
        }
        if (labels.Count == 0)
        {
            return Fail(output, [$"No labels in {paths.LabelsFile}: label the items of a --judge run's review.jsonl and import them with --import-labels first"]);
        }

        var tenants = EvalHost.Tenants(paths.RepositoryRoot, EvalHost.PromptFiles(paths.RepositoryRoot, variantFile: null, mergedFolder: ""));
        var tenantContext = new TenantContext();
        var prompts = new PromptCatalog(tenants, tenantContext);
        var requests = setup.AllCases.Where(c => c.Stage == EvalCaseLoader.DraftStage)
            .Select(c => DraftRequest.Build(c, tenants.Find(c.Tenant)!, prompts, tenantContext))
            .ToList();
        var (groups, skipped) = CalibrationRunner.Plan(labels, requests);
        foreach (var line in skipped.Take(10))
        {
            output.WriteLine($"Skipped label: {line}");
        }
        if (skipped.Count > 10)
        {
            output.WriteLine($"... and {skipped.Count - 10} more skipped labels");
        }

        using var services = EvalHost.Services(configuration, anthropic, handler);
        var judge = Judge(services.GetRequiredService<AnthropicClient>(), settings, anthropic, rubric);
        var runner = new CalibrationRunner(judge, settings.Calibration, environment.Clock);
        if (options.DryRun)
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"Dry run: {labels.Count} labels ({skipped.Count} skipped), {groups.Count} judge calls on {judge.Model}, estimated cost at most {groups.Sum(runner.UpperBound):0.00} USD. No API was called."));
            return BaselineDiff.Passed;
        }
        if (groups.Count == 0)
        {
            return Fail(output, ["No label can be judged with the current cases; judge-calibration.json not written"]);
        }

        output.WriteLine($"Calibrating {judge.Model} on {labels.Count - skipped.Count} labels ({groups.Count} judge calls)...");
        var outcome = await runner.RunAsync(groups, rubric, options.Parallel, options.MaxCostUsd, cancellationToken);
        if (outcome.Result is null)
        {
            var reasons = outcome.Failures.Select(f => $"Judge call failed: {f}").ToList();
            if (outcome.BudgetReached)
            {
                reasons.Add($"Budget of {options.MaxCostUsd.ToString(CultureInfo.InvariantCulture)} USD reached");
            }
            return Fail(output, [.. reasons, "judge-calibration.json not written"]);
        }

        await File.WriteAllTextAsync(paths.CalibrationFile, JsonSerializer.Serialize(outcome.Result, Summary.Json) + "\n", cancellationToken);
        var overall = outcome.Result.Overall;
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Overall: {overall.Labels} labels, agreement {overall.Agreement:0.000}, kappa {overall.Kappa:0.000}, false-pass rate {overall.FalsePass:0.000}"));
        foreach (var (id, criterion) in outcome.Result.Criteria.Where(c => c.Value.Labels > 0))
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{id}: {criterion.Labels} labels, agreement {criterion.Agreement:0.000}, kappa {criterion.Kappa:0.000}, false-pass rate {criterion.FalsePass:0.000}, {(criterion.Trusted ? "trusted" : "not trusted")}"));
        }
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Cost {outcome.CostUsd:0.0000} USD; written {paths.CalibrationFile}"));
        return BaselineDiff.Passed;
    }

    private static string RunFolder(string resultsRoot, TimeProvider clock, string label)
    {
        var stamp = clock.GetLocalNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var suffix = label.Length > 0 ? $"-{label}" : "";
        return Enumerable.Range(2, int.MaxValue - 2)
            .Select(i => Path.Combine(resultsRoot, $"{stamp}-{i}{suffix}"))
            .Prepend(Path.Combine(resultsRoot, stamp + suffix))
            .First(folder => !Directory.Exists(folder));
    }

    /// <summary>The short commit id, or empty outside a git checkout.</summary>
    private static string GitCommit(string repositoryRoot)
    {
        try
        {
            using var git = Process.Start(new ProcessStartInfo("git", "rev-parse --short HEAD")
            {
                WorkingDirectory = repositoryRoot,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            });
            if (git is null)
            {
                return "";
            }
            var commit = git.StandardOutput.ReadToEnd().Trim();
            git.WaitForExit();
            return git.ExitCode == 0 ? commit : "";
        }
        catch (Win32Exception)
        {
            return "";
        }
    }
}
