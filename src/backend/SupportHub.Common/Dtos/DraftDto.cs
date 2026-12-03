using SupportHub.Common.Enums;

namespace SupportHub.Common.Dtos;

public sealed record DraftDto(
    string Id,
    string ConversationId,
    IReadOnlyList<string> TriggerMessageIds,
    string Text,
    double Confidence,
    bool NeedsHuman,
    string Reason,
    string Uncovered,
    string Language,
    string SearchQuery,
    IReadOnlyList<CitationDto> Citations,
    DraftStatus Status,
    string? FinalText,
    string? RejectReason,
    DateTime? ReviewedAt,
    string Model,
    TokenUsageDto Usage,
    DateTime CreatedAt);

public sealed record CitationDto(string ChunkId, string Title, string Url);

public sealed record TokenUsageDto(int InputTokens, int OutputTokens, int CacheReadTokens, int CacheWriteTokens);
