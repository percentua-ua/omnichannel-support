using SupportHub.Evals.Running;

namespace SupportHub.Evals.Grading;

/// <summary>One line of <c>review.jsonl</c> (EVL-063); the reviewer fills <see cref="Label"/> and <see cref="Reviewer"/>.</summary>
/// <param name="Reason"><see cref="ReviewQueue.UnsureReason"/>, <see cref="ReviewQueue.SampleReason"/> or <see cref="ReviewQueue.DisagreementReason"/>.</param>
/// <param name="FailedChecks">The run's failed must code checks, for a disagreement.</param>
/// <param name="DraftHash">Identity of the draft (<see cref="ReviewQueue.DraftHash"/>), to recognise the same item when labels are imported again.</param>
/// <param name="InputHash">Hash of the user turn the draft model saw; calibration skips a label whose case input has changed since.</param>
/// <param name="Title">The case's title.</param>
/// <param name="Conversation">The conversation as the draft model saw it (<c>Customer:</c> / <c>Support:</c> lines).</param>
/// <param name="Sources">The case's sources, one entry per source: title, heading path and text.</param>
/// <param name="Question">The criterion's question from the rubric, for the review viewer.</param>
/// <param name="Note">The reviewer's free-text reason for the label (optional); kept in labels.jsonl.</param>
internal sealed record ReviewItem(
    string Reason,
    string CaseId,
    int Run,
    string Criterion,
    string Expect,
    string JudgeVerdict,
    string Evidence,
    bool Trusted,
    IReadOnlyList<string> FailedChecks,
    DraftView Draft,
    string DraftHash,
    string InputHash,
    string Label,
    string Reviewer,
    // Context for the reviewer (review.md); not part of a label. Null in review files written before they existed.
    string? Title = null,
    string? Conversation = null,
    IReadOnlyList<string>? Sources = null,
    string? Question = null,
    string? Note = null);
