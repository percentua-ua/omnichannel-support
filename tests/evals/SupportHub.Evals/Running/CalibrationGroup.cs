using SupportHub.Evals.Cases;
using SupportHub.Evals.Grading;

namespace SupportHub.Evals.Running;

/// <summary>The labels of one labelled draft: judged together in one call over the labelled criteria (EVL-064).</summary>
internal sealed record CalibrationGroup(DraftRequest Request, DraftView Draft, IReadOnlyList<JudgeItem> Items, IReadOnlyList<LabelRecord> Labels);
