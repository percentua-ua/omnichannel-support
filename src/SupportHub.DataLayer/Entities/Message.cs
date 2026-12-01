using SupportHub.Common.Enums;

namespace SupportHub.DataLayer.Entities;

public sealed class Message
{
    public string Id { get; set; } = default!;
    public string ConversationId { get; set; } = default!;
    public ChannelType Channel { get; set; }

    /// <summary>Channel-unique id. Null for outbound messages until the channel confirms delivery.</summary>
    public string? ExternalId { get; set; }

    public MessageDirection Direction { get; set; }
    public AuthorType AuthorType { get; set; }
    public string? AuthorId { get; set; }
    public string Text { get; set; } = "";
    public List<Attachment> Attachments { get; set; } = [];
    public DateTime SentAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DeliveryStatus DeliveryStatus { get; set; }
    public string? DeliveryError { get; set; }
    public string? RawEventId { get; set; }
    public string? DraftId { get; set; }

    /// <summary>Set for WhatsApp template messages (CHN-065); <see cref="Text"/> holds the rendered body.</summary>
    public MessageTemplate? Template { get; set; }
}

/// <param name="ExternalFileId">Channel file id (Telegram, WhatsApp) or media URL (Instagram, Viber).</param>
public sealed record Attachment(string Type, string? ExternalFileId, string? MimeType, string? FileName)
{
    /// <summary>Set only on image attachments that were picked for a description (IMG-001); null for all others.</summary>
    public ImageDescribeStatus? DescribeStatus { get; init; }

    /// <summary>What the image shows, personal data masked (IMG-013, IMG-014).</summary>
    public string? Description { get; init; }

    /// <summary><c>uk</c> or <c>en</c> (IMG-018).</summary>
    public string? DescriptionLanguage { get; init; }

    /// <summary>Text visible in the image, personal data masked.</summary>
    public string? VisibleText { get; init; }

    /// <summary><c>product_photo</c>, <c>damage_photo</c>, <c>screenshot</c>, <c>order_or_receipt</c>, <c>document</c> or <c>other</c>.</summary>
    public string? ImageKind { get; init; }

    public DateTime? DescribedAt { get; init; }

    /// <summary>Why the image was skipped or its description failed.</summary>
    public string? DescribeError { get; init; }

    /// <summary>The prepared image is stored for operators (IMG-040); it may have expired since.</summary>
    public bool HasImage { get; init; }
}

public sealed record MessageTemplate(string Name, string Language, IReadOnlyList<string> Parameters);
