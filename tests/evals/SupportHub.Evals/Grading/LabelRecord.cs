using System.Text.Json.Serialization;
using SupportHub.Evals.Running;

namespace SupportHub.Evals.Grading;

/// <summary>One line of <c>test-cases/eval-cases/labels.jsonl</c>: a reviewer's label of a judged criterion (EVL-063, EVL-064).</summary>
/// <param name="Label"><c>pass</c> or <c>fail</c>.</param>
/// <param name="Date">Day of the import, <c>yyyy-MM-dd</c>.</param>
/// <param name="DraftHash">Identity of the labelled draft, see <see cref="ReviewQueue.DraftHash"/>.</param>
/// <param name="Draft">The labelled draft, so <c>--calibrate</c> can judge it again.</param>
/// <param name="Note">The reviewer's reason for the label, when given; not part of the label's identity.</param>
internal sealed record LabelRecord(
    string CaseId,
    int Run,
    string Criterion,
    string Label,
    string JudgeVerdict,
    string Reviewer,
    string Date,
    string DraftHash,
    string InputHash,
    DraftView Draft,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Note = null);
