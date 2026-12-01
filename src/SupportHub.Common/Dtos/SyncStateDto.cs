namespace SupportHub.Common.Dtos;

/// <param name="Id"><c>{source}:{scope}</c>, e.g. <c>confluence:SUP</c>.</param>
public sealed record SyncStateDto(
    string Id,
    DateTime? LastRunAt,
    DateTime? LastSuccessAt,
    int DocumentsSeen,
    int DocumentsChanged,
    int DocumentsDeleted,
    int ChunksWritten,
    string? LastError);
