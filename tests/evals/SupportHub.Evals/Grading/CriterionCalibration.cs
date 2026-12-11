namespace SupportHub.Evals.Grading;

internal sealed record CriterionCalibration(int Labels, double Agreement, double Kappa, double FalsePass, bool Trusted);
