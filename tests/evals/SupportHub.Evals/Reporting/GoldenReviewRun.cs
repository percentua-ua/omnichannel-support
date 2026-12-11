namespace SupportHub.Evals.Reporting;

/// <summary>One run's draft of a golden case in <c>golden-review.jsonl</c> (EVL-069); <c>Answer</c> is empty when the run had no draft.</summary>
internal sealed record GoldenReviewRun(int Run, string Answer, bool NeedsHuman, string Notes);
