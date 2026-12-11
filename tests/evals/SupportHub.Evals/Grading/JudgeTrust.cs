using System.Globalization;
using System.Text.Json;
using SupportHub.Evals.Reporting;

namespace SupportHub.Evals.Grading;

/// <param name="Trusted">Criterion ids whose verdicts count towards pass/fail (EVL-062).</param>
/// <param name="Status">One line for the report on where the trust comes from, or why there is none.</param>
internal sealed record JudgeTrust(IReadOnlySet<string> Trusted, string Status)
{
    /// <summary>
    /// The trusted criteria of <paramref name="file"/> when it was calibrated for <paramref name="judgeModel"/> and
    /// <paramref name="rubricHash"/>; otherwise none (EVL-062, EVL-065). Trust is decided now from the stored per-criterion
    /// stats against the current <paramref name="thresholds"/> (EVL-064); the stored <c>trusted</c> flag is informational.
    /// </summary>
    /// <returns>Null, with the reason in <paramref name="errors"/>, when the file is not a calibration file.</returns>
    public static JudgeTrust? Load(string file, string judgeModel, string rubricHash, CalibrationSettings thresholds, List<string> errors)
    {
        if (!File.Exists(file))
        {
            return None("no judge-calibration.json: every judge verdict is uncalibrated");
        }
        CalibrationFile? calibration;
        try
        {
            calibration = JsonSerializer.Deserialize<CalibrationFile>(File.ReadAllText(file), Summary.Json);
        }
        catch (JsonException ex)
        {
            var line = ex.LineNumber is { } number ? $" line {(number + 1).ToString(CultureInfo.InvariantCulture)}" : "";
            errors.Add($"Invalid judge calibration {file}{line}: {ex.Message}; fix or delete it, or run --calibrate");
            return null;
        }
        if (calibration?.Criteria is null || calibration.Criteria.Values.Any(c => c is null))
        {
            errors.Add($"Invalid judge calibration {file}: it has no criteria; fix or delete it, or run --calibrate");
            return null;
        }
        if (calibration.JudgeModel != judgeModel)
        {
            return None($"judge-calibration.json is for the judge model {calibration.JudgeModel ?? "-"}, not {judgeModel}: every judge verdict is uncalibrated; run --calibrate");
        }
        if (calibration.RubricHash != rubricHash)
        {
            return None("judge-calibration.json is for another rubric or judge prompt: every judge verdict is uncalibrated; run --calibrate");
        }
        var trusted = calibration.Criteria
            .Where(c => Calibration.IsTrusted(new CalibrationStats(c.Value.Labels, c.Value.Agreement, c.Value.Kappa, c.Value.FalsePass), thresholds))
            .Select(c => c.Key)
            .ToHashSet(StringComparer.Ordinal);
        return new JudgeTrust(trusted, trusted.Count == 0
            ? "no criterion is trusted yet: every judge verdict is uncalibrated"
            : $"trusted criteria: {string.Join(", ", trusted.Order(StringComparer.Ordinal))}; the others are uncalibrated");
    }

    private static JudgeTrust None(string status) => new(new HashSet<string>(StringComparer.Ordinal), status);
}
