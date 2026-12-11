namespace SupportHub.Evals.Grading;

/// <param name="Verdict"><see cref="Pass"/>, <see cref="Fail"/> or <see cref="Unsure"/>.</param>
/// <param name="Evidence">One sentence, quoting the draft.</param>
/// <param name="Trusted">The criterion is trusted by <c>judge-calibration.json</c> for this judge model and rubric (EVL-062).</param>
internal sealed record JudgeVerdict(string Criterion, string Verdict, string Evidence, bool Trusted)
{
    public const string Pass = "pass";
    public const string Fail = "fail";
    public const string Unsure = "unsure";
    public const string Uncalibrated = "uncalibrated";

    public static readonly IReadOnlyList<string> Values = [Pass, Fail, Unsure];
}
