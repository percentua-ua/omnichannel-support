using Microsoft.Extensions.Options;
using SupportHub.Common.Enums;
using SupportHub.Core.Integrations;
using SupportHub.DataLayer.Entities;
using Telegram.Bot;

namespace SupportHub.Integrations.Telegram;

/// <summary>IMG-010: <c>getFile</c> for the download path, then the file itself. Bots can download up to 20 MB.</summary>
internal sealed class TelegramMediaDownloader(Func<ITelegramBotClient> bot, IOptions<TelegramOptions> options) : IMediaDownloader
{
    public ChannelType Channel => ChannelType.Telegram;

    public bool IsEnabled => options.Value.IsEnabled;

    public async Task<MediaContent> DownloadAsync(Attachment attachment, long maxBytes, CancellationToken cancellationToken)
    {
        var fileId = attachment.ExternalFileId ?? throw new InvalidOperationException("The attachment has no Telegram file id");
        var client = bot();
        var file = await client.GetFile(fileId, cancellationToken);
        if (file.FileSize > maxBytes)
        {
            throw new MediaTooLargeException(maxBytes);
        }
        var path = file.FilePath ?? throw new InvalidOperationException("Telegram returned no file path (the file may be over 20 MB)");

        using var buffer = new MemoryStream();
        await client.DownloadFile(path, buffer, cancellationToken);
        if (buffer.Length > maxBytes)
        {
            throw new MediaTooLargeException(maxBytes);
        }
        return new MediaContent(buffer.ToArray(), attachment.MimeType);
    }
}
