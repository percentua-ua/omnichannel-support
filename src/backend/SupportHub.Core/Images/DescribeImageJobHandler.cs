using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SupportHub.Common.Enums;
using SupportHub.Core.Ai;
using SupportHub.Core.Integrations;
using SupportHub.Core.Jobs;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Repositories;

namespace SupportHub.Core.Images;

/// <summary>The <c>describe_image</c> job payload: one attachment of one message.</summary>
public sealed record DescribeImagePayload(string MessageId, int AttachmentIndex);

/// <summary>
/// Downloads one image, prepares it, keeps it for operators and has Claude describe it (IMG-010..017, IMG-040, IMG-041).
/// The description lands on the attachment; the change stream pushes it to open admin UIs (IMG-031).
/// </summary>
internal sealed class DescribeImageJobHandler(
    IMessageRepository messages,
    IAttachmentImageRepository images,
    IEnumerable<IMediaDownloader> downloaders,
    AnthropicClient claude,
    PromptCatalog prompts,
    IOptions<ImageOptions> imageOptions,
    IOptions<AnthropicOptions> anthropicOptions,
    TimeProvider clock,
    ILogger<DescribeImageJobHandler> logger) : JobHandler<DescribeImagePayload>
{
    internal const int MaxAttempts = 3;

    /// <summary>Room for Claude Haiku 5.5's thinking plus the short JSON answer.</summary>
    private const int MaxTokens = 1024;

    /// <summary>Customer messages before the image that give the description its language and context (IMG-013).</summary>
    private const int ContextMessages = 3;

    private readonly Dictionary<ChannelType, IMediaDownloader> _downloaders = downloaders.ToDictionary(d => d.Channel);

    public override string JobType => JobTypes.DescribeImage;

    public override TimeSpan Timeout => TimeSpan.FromSeconds(60);

    protected override async Task HandleAsync(DescribeImagePayload payload, Job job, CancellationToken cancellationToken)
    {
        if (await FindAsync(payload, cancellationToken) is not { } found)
        {
            logger.LogWarning("Image {AttachmentIndex} of message {MessageId} no longer exists", payload.AttachmentIndex, payload.MessageId);
            return;
        }
        var (message, attachment) = found;
        using var scope = BeginMessageScope(logger, message);

        // IMG-017: a duplicate job, or a retry after the result was saved.
        if (attachment.DescribeStatus != ImageDescribeStatus.Pending)
        {
            return;
        }

        var index = payload.AttachmentIndex;
        var prepared = await DownloadAndPrepareAsync(message, index, attachment, cancellationToken);
        if (prepared is null)
        {
            return;
        }

        if (await StoreForOperatorsAsync(message.Id, index, attachment, prepared, cancellationToken) is not { } stored)
        {
            return;
        }
        attachment = stored;
        var description = await DescribeAsync(message, prepared, cancellationToken);

        var saved = await messages.SetAttachmentAsync(message.Id, index, attachment with
        {
            DescribeStatus = ImageDescribeStatus.Done,
            Description = description.Description,
            DescriptionLanguage = description.Language,
            VisibleText = description.VisibleText,
            ImageKind = description.Kind,
            DescribedAt = clock.GetUtcNow().UtcDateTime,
            DescribeError = null
        }, cancellationToken);
        if (!saved)
        {
            await DeletedMeanwhileAsync(message.Id, index, cancellationToken);
            return;
        }

        logger.LogInformation("Image {AttachmentIndex} of message {MessageId} described as {ImageKind} ({Width}×{Height})",
            index, message.Id, description.Kind, prepared.Width, prepared.Height);
    }

    /// <summary>IMG-016: after the last attempt the image is marked failed; drafts then show <c>[photo]</c>.</summary>
    protected override async Task OnDeadAsync(DescribeImagePayload payload, string error, CancellationToken cancellationToken)
    {
        if (await FindAsync(payload, cancellationToken) is not { } found
            || found.Attachment.DescribeStatus != ImageDescribeStatus.Pending)
        {
            return;
        }
        logger.LogError("Image {AttachmentIndex} of message {MessageId} could not be described: {Error}", payload.AttachmentIndex, payload.MessageId, error);
        await messages.SetAttachmentAsync(payload.MessageId, payload.AttachmentIndex,
            found.Attachment with { DescribeStatus = ImageDescribeStatus.Failed, DescribeError = error }, cancellationToken);
    }

    /// <summary>The message and the attachment the job is for, or null when either is gone.</summary>
    private async Task<(Message Message, Attachment Attachment)?> FindAsync(DescribeImagePayload payload, CancellationToken cancellationToken)
    {
        var message = await messages.GetAsync(payload.MessageId, cancellationToken);
        return message is not null && payload.AttachmentIndex >= 0 && payload.AttachmentIndex < message.Attachments.Count
            ? (message, message.Attachments[payload.AttachmentIndex])
            : null;
    }

    /// <summary>
    /// Downloads and shrinks the image (IMG-010..012). Returns null, with the attachment marked skipped, when the channel
    /// can't download files, the file is too large, or it isn't a readable image.
    /// </summary>
    private async Task<PreparedImage?> DownloadAndPrepareAsync(Message message, int index, Attachment attachment, CancellationToken cancellationToken)
    {
        var settings = imageOptions.Value;
        if (!_downloaders.TryGetValue(message.Channel, out var downloader) || !downloader.IsEnabled)
        {
            await SkipAsync(message.Id, index, attachment, $"{message.Channel} attachments can't be downloaded", cancellationToken);
            return null;
        }

        MediaContent media;
        try
        {
            media = await downloader.DownloadAsync(attachment, settings.MaxDownloadBytes, cancellationToken);
        }
        catch (MediaTooLargeException ex)
        {
            await SkipAsync(message.Id, index, attachment, ex.Message, cancellationToken);
            return null;
        }

        var prepared = ImagePreparer.Prepare(media.Bytes, settings.MaxLongEdge);
        if (prepared is null)
        {
            // The content type tells a real unreadable image apart from a download that returned something else (e.g. HTML).
            var reason = media.MimeType is { Length: > 0 } type
                ? $"The file is not an image that can be read ({type})"
                : "The file is not an image that can be read";
            await SkipAsync(message.Id, index, attachment, reason, cancellationToken);
        }
        return prepared;
    }

    /// <summary>
    /// IMG-040, IMG-041: keeps the prepared image for operators before Claude is called, so it can be opened even if the
    /// description fails. Returns the attachment as saved, or null when the message was deleted meanwhile (INB-030).
    /// </summary>
    private async Task<Attachment?> StoreForOperatorsAsync(string messageId, int index, Attachment attachment, PreparedImage prepared, CancellationToken cancellationToken)
    {
        var settings = imageOptions.Value;
        if (!settings.StoreForOperators || attachment.HasImage)
        {
            return attachment;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        await images.SaveAsync(messageId, index, new StoredImage(prepared.MimeType, prepared.Bytes),
            now, now.AddDays(settings.RetentionDays), cancellationToken);
        var stored = attachment with { HasImage = true };
        if (!await messages.SetAttachmentAsync(messageId, index, stored, cancellationToken))
        {
            await DeletedMeanwhileAsync(messageId, index, cancellationToken);
            return null;
        }
        return stored;
    }

    /// <summary>INB-030: the conversation was deleted while the job ran; the image it may have stored goes too.</summary>
    private async Task DeletedMeanwhileAsync(string messageId, int index, CancellationToken cancellationToken)
    {
        await images.DeleteForMessagesAsync([messageId], session: null, cancellationToken);
        logger.LogWarning("Image {AttachmentIndex} of message {MessageId}: the message was deleted while it was described", index, messageId);
    }

    /// <summary>Asks Claude to describe the image in the light of the customer's recent text (IMG-013, IMG-014).</summary>
    private async Task<ImageDescription> DescribeAsync(Message message, PreparedImage prepared, CancellationToken cancellationToken)
    {
        var customerTexts = await CustomerTextsAsync(message, cancellationToken);
        var ai = anthropicOptions.Value;
        var result = await claude.CompleteJsonAsync(
            "image_describe",
            ai.ResolvedVisionModel,
            prompts.Get(PromptCatalog.ImageSystem),
            ImagePrompts.UserContent(prepared.Bytes, prepared.MimeType, customerTexts),
            ImagePrompts.Schema,
            MaxTokens,
            ai.ResolvedVisionModelEffort,
            cancellationToken);
        return ImagePrompts.Read(result.Output);
    }

    private async Task SkipAsync(string messageId, int index, Attachment attachment, string reason, CancellationToken cancellationToken)
    {
        logger.LogInformation("Image {AttachmentIndex} of message {MessageId} skipped: {Reason}", index, messageId, reason);
        await messages.SetAttachmentAsync(messageId, index,
            attachment with { DescribeStatus = ImageDescribeStatus.Skipped, DescribeError = reason }, cancellationToken);
    }

    /// <summary>The image's caption and the customer's last few messages before it, oldest first.</summary>
    private async Task<List<string>> CustomerTextsAsync(Message message, CancellationToken cancellationToken)
    {
        var recent = await messages.ListAsync(message.ConversationId, before: message.SentAt, ContextMessages * 2, cancellationToken);
        var texts = recent
            .Where(m => m.Direction == MessageDirection.Inbound && !string.IsNullOrWhiteSpace(m.Text))
            .Take(ContextMessages - 1)
            .Reverse()
            .Select(m => m.Text)
            .ToList();
        texts.Add(message.Text);
        return texts;
    }
}
