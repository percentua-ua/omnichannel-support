using SupportHub.Common.Enums;
using SupportHub.Core.Integrations;
using SupportHub.DataLayer.Entities;

namespace SupportHub.Integrations.Media;

/// <summary>
/// IMG-010 for channels whose webhook carries a CDN URL (Instagram, Viber). The URLs expire, so the job runs right
/// after ingest. Only HTTPS URLs are fetched.
/// </summary>
internal sealed class UrlMediaDownloader(ChannelType channel, HttpClient http, Func<bool> isEnabled) : IMediaDownloader
{
    public const string HttpClientName = "media";

    public ChannelType Channel => channel;

    public bool IsEnabled => isEnabled();

    public Task<MediaContent> DownloadAsync(Attachment attachment, long maxBytes, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(attachment.ExternalFileId, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException($"The {channel} attachment has no HTTPS media URL");
        }
        return MediaHttp.GetAsync(http, url, maxBytes, cancellationToken);
    }
}
