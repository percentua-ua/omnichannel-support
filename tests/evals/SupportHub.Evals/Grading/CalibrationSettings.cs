namespace SupportHub.Evals.Grading;

/// <summary><c>Evals:Calibration</c>: when a judge criterion is trusted (EVL-064, spec Decisions 4).</summary>
internal sealed class CalibrationSettings
{
    public int MinLabels { get; set; } = 30;
    public double MinAgreement { get; set; } = 0.9;
    public double MaxFalsePass { get; set; } = 0.05;
}
