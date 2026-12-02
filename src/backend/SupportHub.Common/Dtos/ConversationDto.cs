using SupportHub.Common.Enums;

namespace SupportHub.Common.Dtos;

public sealed record ConversationDto(
    string Id,
    string ContactId,
    ChannelType Channel,
    string Title,
    ConversationStatus Status,
    DateTime LastMessageAt,
    string LastMessagePreview,
    int UnreadCount,
    bool IsDrafting,
    string? LastDraftError,
    ReplyWindowDto ReplyWindow);
