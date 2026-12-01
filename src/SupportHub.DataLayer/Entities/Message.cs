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

public sealed record Attachment(string Type, string? ExternalFileId, string? MimeType, string? FileName);

public sealed record MessageTemplate(string Name, string Language, IReadOnlyList<string> Parameters);
