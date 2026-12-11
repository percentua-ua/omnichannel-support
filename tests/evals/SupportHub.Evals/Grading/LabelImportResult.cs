namespace SupportHub.Evals.Grading;

/// <param name="Added">Labels of items that had no label from the same reviewer yet.</param>
/// <param name="Updated">Corrected labels: the same item and reviewer had another label, which the new line now supersedes.</param>
/// <param name="Duplicates">Labelled items already in <c>labels.jsonl</c> with the same label (same case, draft, input, criterion and reviewer).</param>
/// <param name="Unlabelled">Items the reviewer left without a label.</param>
/// <param name="Errors">Problems that stop the import; nothing is written when there are any.</param>
internal sealed record LabelImportResult(int Added, int Updated, int Duplicates, int Unlabelled, IReadOnlyList<string> Errors);
