namespace SupportHub.Core.Domain;

public sealed class Conversation
{
    public string Id { get; set; } = default!;
    public string ContactId { get; set; } = default!;
    public ChannelType Channel { get; set; }
    public string ExternalChatId { get; set; } = default!;
    public string Title { get; set; } = "";
    public ConversationStatus Status { get; set; }
    public DateTime LastMessageAt { get; set; }
    public DateTime? LastInboundAt { get; set; }
    public string LastMessagePreview { get; set; } = "";
    public int UnreadCount { get; set; }

    /// <summary>When set, a draft should be generated once this moment passes (debounces bursts of messages).</summary>
    public DateTime? DraftDueAt { get; set; }

    /// <summary>Lease held by the worker that is currently generating a draft.</summary>
    public DateTime? DraftLockedUntil { get; set; }

    public string? LastDraftError { get; set; }
    public DateTime CreatedAt { get; set; }
}
