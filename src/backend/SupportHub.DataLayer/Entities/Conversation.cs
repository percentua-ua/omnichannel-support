using SupportHub.Common.Enums;

namespace SupportHub.DataLayer.Entities;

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

    /// <summary>
    /// W3C <c>traceparent</c> of the inbound message that last scheduled a draft, so draft generation joins the
    /// trace of the message that caused it.
    /// </summary>
    public string? DraftTraceParent { get; set; }

    /// <summary>Lock held by the worker that is currently generating a draft; expires on its own if that worker dies.</summary>
    public DateTime? DraftLockedUntil { get; set; }

    /// <summary>The worker holding <see cref="DraftLockedUntil"/>; only it may renew or release the lock.</summary>
    public string? DraftLockedBy { get; set; }

    public string? LastDraftError { get; set; }
    public DateTime CreatedAt { get; set; }
}
