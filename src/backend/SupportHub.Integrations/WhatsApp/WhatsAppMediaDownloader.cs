using Microsoft.Extensions.Options;
using SupportHub.Common.Enums;
using SupportHub.Core.Integrations;
using SupportHub.DataLayer.Entities;

namespace SupportHub.Integrations.WhatsApp;

internal sealed class WhatsAppMediaDownloader(WhatsAppClient client, IOptions<WhatsAppOptions> options) : IMediaDownloader
{
    public ChannelType Channel => ChannelType.WhatsApp;

    public bool IsEnabled => options.Value.IsEnabled;

    public Task<MediaContent> DownloadAsync(Attachment attachment, long maxBytes, CancellationToken cancellationToken) =>
        client.DownloadMediaAsync(
            attachment.ExternalFileId ?? throw new InvalidOperationException("The attachment has no WhatsApp media id"),
            maxBytes,
            cancellationToken);
}
