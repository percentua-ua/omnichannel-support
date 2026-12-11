using SupportHub.DataLayer.Entities;

namespace SupportHub.Evals.Grading;

/// <summary>The judge call of one run (EVL-060): one verdict per judge item of the case, or the error of the call.</summary>
internal sealed record JudgeResult(
    string Model,
    IReadOnlyList<JudgeVerdict> Verdicts,
    TokenUsage? Usage,
    long? LatencyMs,
    double CostUsd,
    string? Error);
