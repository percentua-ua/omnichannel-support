using SupportHub.Common.Enums;

namespace SupportHub.DataLayer.Entities;

public sealed class Draft
{
    public string Id { get; set; } = default!;
    public string ConversationId { get; set; } = default!;
    public List<string> TriggerMessageIds { get; set; } = [];
    public string Text { get; set; } = "";
    public double Confidence { get; set; }
    public bool NeedsHuman { get; set; }
    public string Reason { get; set; } = "";
    public string Uncovered { get; set; } = "";
    public string Language { get; set; } = "";
    public string SearchQuery { get; set; } = "";
    public List<Citation> Citations { get; set; } = [];
    public DraftStatus Status { get; set; }
    public string? FinalText { get; set; }
    public string? RejectReason { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string Model { get; set; } = "";
    public TokenUsage Usage { get; set; } = new(0, 0, 0, 0);
    public DateTime CreatedAt { get; set; }
}

public sealed record Citation(string ChunkId, string Title, string Url);

public sealed record TokenUsage(int InputTokens, int OutputTokens, int CacheReadTokens, int CacheWriteTokens);
