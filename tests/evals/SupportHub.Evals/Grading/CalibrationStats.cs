namespace SupportHub.Evals.Grading;

/// <param name="Agreement">Share of labels where the judge's verdict equals the human label.</param>
/// <param name="Kappa">Cohen's kappa of judge verdicts (pass, fail, unsure) against human labels (pass, fail).</param>
/// <param name="FalsePass">Share of labels where the judge said pass and the human fail.</param>
internal sealed record CalibrationStats(int Labels, double Agreement, double Kappa, double FalsePass);
