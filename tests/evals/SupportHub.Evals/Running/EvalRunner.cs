using System.Collections.Concurrent;
using System.Diagnostics;
using SupportHub.Core.Ai;
using SupportHub.DataLayer.Entities;
using SupportHub.Evals.Grading;

namespace SupportHub.Evals.Running;

internal sealed record DraftView(string Answer, bool NeedsHuman, string Reason, string Uncovered, string Language, double Confidence);

/// <param name="Status"><see cref="Passed"/>, <see cref="Failed"/> or <see cref="NotRun"/> (budget reached, EVL-050).</param>
internal sealed record RunRecord(
    string CaseId,
    int Run,
    string Status,
    string Model,
    string SystemHash,
    string RequestHash,
    string? RawOutput,
    DraftView? Draft,
    IReadOnlyList<CheckResult> Checks,
    TokenUsage? Usage,
    long? LatencyMs,
    double CostUsd,
    string? Error)
{
    public const string Passed = "passed";
    public const string Failed = "failed";
    public const string NotRun = "not_run";

    // The judge call of the run (EVL-060); null when the judge didn't run for it.
    public JudgeResult? Judge { get; init; }
}

internal sealed record RunOutcome(IReadOnlyList<RunRecord> Runs, bool BudgetReached);

/// <summary>
/// Runs every case N times against the model (EVL-030), with a cache warm-up, a parallelism limit (EVL-051) and a
/// budget (EVL-050); with a judge, each run of a case with judge items is judged after its code checks (EVL-060).
/// </summary>
internal sealed class EvalRunner(AnthropicClient client, AnthropicOptions anthropic, TimeProvider clock, LlmJudge? judge = null, IReadOnlySet<string>? trustedCriteria = null)
{
    public const string Operation = "eval_draft";

    // Trusted judge verdicts become must checks with this prefix (EVL-062); uncalibrated ones never do.
    public const string JudgeCheckPrefix = "judge.";

    private readonly IReadOnlySet<string> _trusted = trustedCriteria ?? new HashSet<string>(StringComparer.Ordinal);

    public async Task<RunOutcome> RunAsync(
        IReadOnlyList<DraftRequest> requests, int runs, int parallel, double maxCostUsd, CancellationToken cancellationToken)
    {
        // Interleaved across cases, so a rate-limit burst doesn't hit one case's runs together.
        var items = Enumerable.Range(1, runs).SelectMany(run => requests.Select(request => (Request: request, Run: run))).ToList();
        // The first call per system prefix goes alone and writes the prompt cache the others then read.
        var warmUps = items.GroupBy(item => item.Request.SystemHash).Select(group => group.First()).ToList();
        // Until a billed call has finished, a call in flight is expected to cost the worst case.
        var budget = new Budget(maxCostUsd, requests.Max(UpperBoundRunCostUsd));
        var records = new ConcurrentBag<RunRecord>();

        foreach (var (request, run) in warmUps)
        {
            records.Add(await RunOnceAsync(request, run, budget, cancellationToken));
        }
        await Parallel.ForEachAsync(
            items.Except(warmUps),
            new ParallelOptions { MaxDegreeOfParallelism = parallel, CancellationToken = cancellationToken },
            async (item, token) => records.Add(await RunOnceAsync(item.Request, item.Run, budget, token)));

        var order = requests.Select((request, index) => (request.Case.Id, index)).ToDictionary(x => x.Id, x => x.index);
        return new RunOutcome([.. records.OrderBy(r => order[r.CaseId]).ThenBy(r => r.Run)], budget.Reached);
    }

    private async Task<RunRecord> RunOnceAsync(DraftRequest request, int run, Budget budget, CancellationToken cancellationToken)
    {
        var model = anthropic.Model;
        var requestHash = DraftRequest.Hash($"{model}\n{string.Join("\n\n", request.System)}\n\n{request.User}");
        if (!budget.TryStart())
        {
            return new RunRecord(request.Case.Id, run, RunRecord.NotRun, model, request.SystemHash, requestHash, null, null, [], null, null, 0, null);
        }

        var started = Stopwatch.GetTimestamp();
        StructuredResult result;
        try
        {
            result = await client.CompleteJsonAsync(
                Operation, model, request.System, request.User, DraftPrompts.DraftSchema, anthropic.MaxTokens, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // EVL-023: a failed run. An HTTP error (after the client's retries) is not billed; max_tokens, refusal,
            // empty or invalid JSON and timeouts may be, without usage in hand, so they are charged the worst case.
            var charged = ex is HttpRequestException ? 0 : request.UpperBoundCostUsd(anthropic);
            budget.Finish(charged, billed: charged > 0);
            return new RunRecord(request.Case.Id, run, RunRecord.Failed, model, request.SystemHash, requestHash, null, null,
                [new CheckResult(DraftChecks.Call, Must: true, Passed: false, ex.Message)], null,
                (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds, charged, ex.Message);
        }
        var latency = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        var cost = AnthropicClient.EstimateCostUsd(result.Usage, anthropic.Prices.GetValueOrDefault(model));

        var draft = DraftService.BuildDraft(
            request.Case.Id, request.History, query: "", request.Hits, result, model, clock.GetUtcNow().UtcDateTime);
        var view = new DraftView(draft.Text, draft.NeedsHuman, draft.Reason, draft.Uncovered, draft.Language, draft.Confidence);
        List<CheckResult> checks =
        [
            new(DraftChecks.Call, Must: true, Passed: true, ""),
            .. DraftChecks.Grade(request.Case, new Grading.DraftOutput(result.Output, draft, request.User, request.Hits.Count))
        ];

        JudgeResult? judged = null;
        if (judge is not null && request.Case.Judge.Count > 0)
        {
            judged = await judge.JudgeAsync(request.User, view, request.Case.Judge, request.Case.Golden?.Answer, _trusted, cancellationToken);
            checks.AddRange(TrustedJudgeChecks(request, judged));
        }
        // The judge call is part of the run: its cost counts towards the budget with the draft call's (EVL-060).
        budget.Finish(cost + (judged?.CostUsd ?? 0), billed: true);

        var passed = checks.Where(c => c.Must).All(c => c.Passed);
        return new RunRecord(
            request.Case.Id, run, passed ? RunRecord.Passed : RunRecord.Failed, model, request.SystemHash, requestHash,
            result.Output.GetRawText(), view, checks, result.Usage, latency, cost, null)
        {
            Judge = judged
        };
    }

    /// <summary>Worst case of a run: the draft call, plus the judge call when the case is judged.</summary>
    private double UpperBoundRunCostUsd(DraftRequest request) =>
        request.UpperBoundCostUsd(anthropic)
        + (judge is not null && request.Case.Judge.Count > 0
            ? judge.UpperBoundCostUsd(request.User, request.Case.Judge, request.Case.Golden?.Answer)
            : 0);

    /// <summary>
    /// EVL-062: a trusted criterion passes only with the verdict <c>pass</c>. A failed judge call yields no check - it is
    /// no quality failure; it leaves the whole run not completed instead (EVL-035). Uncalibrated verdicts yield no check.
    /// </summary>
    private IEnumerable<CheckResult> TrustedJudgeChecks(DraftRequest request, JudgeResult judged) =>
        judged.Error is not null
            ? []
            : request.Case.Judge.Where(item => _trusted.Contains(item.Rubric)).Select(item =>
            {
                var verdict = judged.Verdicts.First(v => v.Criterion == item.Rubric);
                return new CheckResult(JudgeCheckPrefix + item.Rubric, Must: true, Passed: verdict.Verdict == JudgeVerdict.Pass, $"{verdict.Verdict}: {verdict.Evidence}");
            });
}
