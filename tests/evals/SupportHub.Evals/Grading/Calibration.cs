namespace SupportHub.Evals.Grading;

/// <summary>Agreement, Cohen's kappa, false-pass rate and trust of judge verdicts against human labels (EVL-064).</summary>
internal static class Calibration
{
    /// <param name="pairs">The judge's verdict and the human label (pass or fail) of each labelled item.</param>
    public static CalibrationStats Compute(IReadOnlyCollection<(string Judge, string Human)> pairs)
    {
        if (pairs.Count == 0)
        {
            return new CalibrationStats(0, 0, 0, 0);
        }
        double total = pairs.Count;
        var agreement = pairs.Count(p => p.Judge == p.Human) / total;
        // Chance agreement: per category, the share of judge verdicts times the share of human labels in it.
        var expected = JudgeVerdict.Values.Sum(v => (pairs.Count(p => p.Judge == v) / total) * (pairs.Count(p => p.Human == v) / total));
        var kappa = expected >= 1 ? (agreement >= 1 ? 1 : 0) : (agreement - expected) / (1 - expected);
        var falsePass = pairs.Count(p => p is { Judge: JudgeVerdict.Pass, Human: JudgeVerdict.Fail }) / total;
        return new CalibrationStats(pairs.Count, Round(agreement), Round(kappa), Round(falsePass));
    }

    public static bool IsTrusted(CalibrationStats stats, CalibrationSettings thresholds) =>
        stats.Labels >= thresholds.MinLabels && stats.Agreement >= thresholds.MinAgreement && stats.FalsePass <= thresholds.MaxFalsePass;

    private static double Round(double value) => Math.Round(value, 4);
}
