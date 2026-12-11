namespace SupportHub.Evals.Reporting;

/// <summary>
/// One line of <c>golden-review.jsonl</c> (EVL-069): a golden case with everything a reviewer needs to sign it off. The
/// reviewer fills <see cref="Reviewer"/>, <see cref="Verdict"/> (<c>pass</c> / <c>fail</c>) and optionally <see cref="Note"/>;
/// <c>--sign-off</c> copies them into <c>golden-run-log.md</c>.
/// </summary>
/// <param name="PreScreen">The run log's pre-screen, e.g. <c>pass (3/3)</c>.</param>
/// <param name="Notes">The run log's notes: failed checks and judge verdicts that weren't <c>pass</c>.</param>
internal sealed record GoldenReviewItem(
    string Tc,
    string CaseId,
    string Title,
    string Conversation,
    string GoldenAnswer,
    string PreScreen,
    string Notes,
    IReadOnlyList<GoldenReviewRun> Runs,
    string Reviewer,
    string Verdict,
    string? Note = null);
