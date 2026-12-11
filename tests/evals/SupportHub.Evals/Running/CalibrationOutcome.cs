using SupportHub.Evals.Grading;

namespace SupportHub.Evals.Running;

/// <param name="Result">The calibration to write; null when judge calls failed or the budget stopped the run.</param>
/// <param name="Failures">Judge calls that failed, as "case: error".</param>
internal sealed record CalibrationOutcome(CalibrationFile? Result, int Calls, double CostUsd, IReadOnlyList<string> Failures, bool BudgetReached);
