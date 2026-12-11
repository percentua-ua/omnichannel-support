namespace SupportHub.Evals.Grading;

/// <summary><c>tests/evals/judge-calibration.json</c>, written by <c>--calibrate</c> (EVL-064).</summary>
/// <param name="RubricHash">Hash of the judge system prompt (instructions + rubric); see <see cref="LlmJudge.RubricHash"/>.</param>
internal sealed record CalibrationFile(
    int Schema,
    DateTimeOffset CreatedAt,
    string JudgeModel,
    string RubricHash,
    CalibrationSettings Thresholds,
    CalibrationStats Overall,
    SortedDictionary<string, CriterionCalibration> Criteria);
