using SupportHub.Common.Enums;

namespace SupportHub.Common.Dtos;

/// <param name="ExternalId">Channel-unique id. Null for outbound messages until the channel confirms delivery.</param>
/// <param name="Template">Set for WhatsApp template messages (CHN-065); <paramref name="Text"/> holds the rendered body.</param>
public sealed record MessageDto(
    string Id,
    string ConversationId,
    ChannelType Channel,
    string? ExternalId,
    MessageDirection Direction,
    AuthorType AuthorType,
    string? AuthorId,
    string Text,
    IReadOnlyList<AttachmentDto> Attachments,
    DateTime SentAt,
    DateTime CreatedAt,
    DeliveryStatus DeliveryStatus,
    string? DeliveryError,
    string? RawEventId,
    string? DraftId,
    MessageTemplateDto? Template);

public sealed record AttachmentDto(string Type, string? ExternalFileId, string? MimeType, string? FileName);

public sealed record MessageTemplateDto(string Name, string Language, IReadOnlyList<string> Parameters);
