using SupportHub.Common.Enums;
using SupportHub.DataLayer.Entities;

namespace SupportHub.Core.Integrations;

/// <summary>A customer message normalized from any channel.</summary>
public sealed record InboundMessage(
    ChannelType Channel,
    string ExternalChatId,
    string ExternalMessageId,
    string ChatTitle,
    InboundSender Sender,
    string Text,
    IReadOnlyList<Attachment> Attachments,
    DateTime SentAt);

public sealed record InboundSender(string ExternalId, string DisplayName, string? Username);

/// <param name="Window">The reply window when sending (CHN-060); adapters that don't have one ignore it.</param>
/// <param name="Template">Set for WhatsApp template messages; <paramref name="Text"/> is then the rendered body.</param>
public sealed record OutboundMessage(
    string ExternalChatId,
    string Text,
    ReplyWindowState Window = ReplyWindowState.Open,
    MessageTemplate? Template = null);

public sealed record SendResult(string ExternalMessageId, DateTime SentAt);

public interface IChannelAdapter
{
    ChannelType Channel { get; }

    /// <summary>False when the current tenant hasn't configured the channel.</summary>
    bool IsEnabled => true;

    Task<SendResult> SendAsync(OutboundMessage message, CancellationToken cancellationToken);
}

/// <summary>A downloaded attachment.</summary>
/// <param name="MimeType">As reported by the channel; may be null or generic. Image decoding doesn't rely on it.</param>
public sealed record MediaContent(byte[] Bytes, string? MimeType);

/// <summary>Downloads inbound attachments of one channel (IMG-010).</summary>
public interface IMediaDownloader
{
    ChannelType Channel { get; }

    /// <summary>False when the current tenant hasn't configured the channel.</summary>
    bool IsEnabled => true;

    /// <exception cref="MediaTooLargeException">The file is larger than <paramref name="maxBytes"/>.</exception>
    Task<MediaContent> DownloadAsync(Attachment attachment, long maxBytes, CancellationToken cancellationToken);
}

/// <summary>A download is larger than allowed (IMG-011); retrying can't help.</summary>
public sealed class MediaTooLargeException(long maxBytes)
    : Exception($"The file is larger than {maxBytes / (1024 * 1024)} MB");

/// <summary>The channel rejected the message and retrying can't help (CHN-064).</summary>
public sealed class PermanentDeliveryException(string message, Exception? innerException = null) : Exception(message, innerException);
