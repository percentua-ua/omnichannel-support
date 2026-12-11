using System.Collections.Concurrent;
using SupportHub.Evals.Grading;

namespace SupportHub.Evals.Running;

/// <summary>
/// <c>--calibrate</c> (EVL-064): judges every labelled draft again with the current judge and rubric and compares the
/// verdicts with the human labels per criterion.
/// </summary>
internal sealed class CalibrationRunner(LlmJudge judge, CalibrationSettings thresholds, TimeProvider clock)
{
    /// <summary>
    /// Groups the latest labels (<see cref="ReviewQueue.Latest"/>) by labelled draft (<see cref="ReviewQueue.DraftHash"/>). A label is skipped (with the reason) when its case is gone, the case has no
    /// judge item for the criterion any more, or the case input changed since the draft was labelled.
    /// </summary>
    public static (List<CalibrationGroup> Groups, List<string> Skipped) Plan(IReadOnlyList<LabelRecord> labels, IReadOnlyList<DraftRequest> requests)
    {
        var requestsById = requests.ToDictionary(r => r.Case.Id, StringComparer.Ordinal);
        var skipped = new List<string>();
        var usable = new List<(LabelRecord Label, DraftRequest Request)>();
        foreach (var label in ReviewQueue.Latest(labels))
        {
            var problem = !requestsById.TryGetValue(label.CaseId, out var request) ? "the case doesn't exist any more"
                : request.Case.Judge.All(j => j.Rubric != label.Criterion) ? $"the case has no judge item {label.Criterion} any more"
                : label.InputHash != DraftRequest.Hash(request.User) ? "the case input changed since it was labelled"
                : null;
            if (problem is null)
            {
                usable.Add((label, request!));
            }
            else
            {
                skipped.Add($"{label.CaseId} run {label.Run}, {label.Criterion}: {problem}");
            }
        }
        var groups = usable
            .GroupBy(x => (x.Label.CaseId, DraftHash: ReviewQueue.DraftHash(x.Label.Draft), x.Label.InputHash))
            .Select(g =>
            {
                var request = g.First().Request;
                var criteria = g.Select(x => x.Label.Criterion).ToHashSet(StringComparer.Ordinal);
                return new CalibrationGroup(request, g.First().Label.Draft, request.Case.Judge.Where(j => criteria.Contains(j.Rubric)).ToList(),
                    g.Select(x => x.Label).ToList());
            })
            .ToList();
        return (groups, skipped);
    }

    public async Task<CalibrationOutcome> RunAsync(
        IReadOnlyList<CalibrationGroup> groups, JudgeRubric rubric, int parallel, double maxCostUsd, CancellationToken cancellationToken)
    {
        var budget = new Budget(maxCostUsd, groups.Count == 0 ? 0 : groups.Max(UpperBound));
        var pairs = new ConcurrentBag<(string Criterion, string Judge, string Human)>();
        var failures = new ConcurrentBag<string>();
        var calls = 0;
        double cost = 0;
        var costLock = new Lock();
        // Calibration needs no trust: verdicts are compared with the labels, never counted towards a run.
        var noTrust = new HashSet<string>(StringComparer.Ordinal);

        await Parallel.ForEachAsync(groups, new ParallelOptions { MaxDegreeOfParallelism = parallel, CancellationToken = cancellationToken },
            async (group, token) =>
            {
                if (!budget.TryStart())
                {
                    return;
                }
                var result = await judge.JudgeAsync(group.Request.User, group.Draft, group.Items, group.Request.Case.Golden?.Answer, noTrust, token);
                budget.Finish(result.CostUsd, billed: result.CostUsd > 0);
                lock (costLock)
                {
                    calls++;
                    cost += result.CostUsd;
                }
                if (result.Error is not null)
                {
                    failures.Add($"{group.Request.Case.Id}: {result.Error}");
                    return;
                }
                foreach (var label in group.Labels)
                {
                    pairs.Add((label.Criterion, result.Verdicts.First(v => v.Criterion == label.Criterion).Verdict, label.Label));
                }
            });

        if (budget.Reached || !failures.IsEmpty)
        {
            return new CalibrationOutcome(null, calls, cost, [.. failures.Order(StringComparer.Ordinal)], budget.Reached);
        }
        var criteria = new SortedDictionary<string, CriterionCalibration>(StringComparer.Ordinal);
        foreach (var criterion in rubric.Criteria)
        {
            var stats = Calibration.Compute(pairs.Where(p => p.Criterion == criterion.Id).Select(p => (p.Judge, p.Human)).ToList());
            criteria[criterion.Id] = new CriterionCalibration(stats.Labels, stats.Agreement, stats.Kappa, stats.FalsePass, Calibration.IsTrusted(stats, thresholds));
        }
        var overall = Calibration.Compute(pairs.Select(p => (p.Judge, p.Human)).ToList());
        return new CalibrationOutcome(
            new CalibrationFile(1, clock.GetUtcNow(), judge.Model, judge.RubricHash, thresholds, overall, criteria), calls, cost, [], false);
    }

    public double UpperBound(CalibrationGroup group) =>
        judge.UpperBoundCostUsd(group.Request.User, group.Items, group.Request.Case.Golden?.Answer);
}
