namespace SupportHub.Evals.Grading;

/// <summary>One criterion of <c>test-cases/eval-cases/judge-rubric.yaml</c> (EVL-060).</summary>
internal sealed class RubricCriterion
{
    public string Id { get; set; } = "";
    public string Question { get; set; } = "";
    public string PassIf { get; set; } = "";
    public string FailIf { get; set; } = "";
}
