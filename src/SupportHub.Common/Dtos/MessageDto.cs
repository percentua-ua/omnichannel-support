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

/// <param name="DescribeStatus">Set only on images picked for a description (IMG-001).</param>
/// <param name="Description">What the image shows, personal data masked (IMG-013).</param>
/// <param name="DescriptionLanguage"><c>uk</c> or <c>en</c>.</param>
/// <param name="VisibleText">Text visible in the image, personal data masked.</param>
/// <param name="HasImage">The image can be fetched from <c>/api/messages/{id}/attachments/{index}/image</c> until it expires (IMG-042).</param>
public sealed record AttachmentDto(
    string Type,
    string? ExternalFileId,
    string? MimeType,
    string? FileName,
    ImageDescribeStatus? DescribeStatus = null,
    string? Description = null,
    string? DescriptionLanguage = null,
    string? VisibleText = null,
    string? ImageKind = null,
    DateTime? DescribedAt = null,
    string? DescribeError = null,
    bool HasImage = false);

public sealed record MessageTemplateDto(string Name, string Language, IReadOnlyList<string> Parameters);
