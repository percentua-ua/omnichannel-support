namespace SupportHub.Common.Dtos;

/// <param name="FinalText">Edited text; null or unchanged text approves the draft as is.</param>
public sealed record ApproveDraftRequest(string? FinalText);
