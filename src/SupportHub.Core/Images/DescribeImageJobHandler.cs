using System.Diagnostics;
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
    IOptions<ImageOptions> imageOptions,
    IOptions<AnthropicOptions> anthropicOptions,
    TimeProvider clock,
    ILogger<DescribeImageJobHandler> logger) : IJobHandler
{
    internal const int MaxAttempts = 3;

    /// <summary>Room for Claude Haiku 5.5's thinking plus the short JSON answer.</summary>
    private const int MaxTokens = 1024;

    /// <summary>Customer messages before the image that give the description its language and context (IMG-013).</summary>
    private const int ContextMessages = 3;

    private readonly Dictionary<ChannelType, IMediaDownloader> _downloaders = downloaders.ToDictionary(d => d.Channel);

    public string JobType => JobTypes.DescribeImage;

    public TimeSpan Timeout => TimeSpan.FromSeconds(60);

    public async Task HandleAsync(Job job, CancellationToken cancellationToken)
    {
        var payload = JobQueue.ReadPayload<DescribeImagePayload>(job);
        var message = await messages.GetAsync(payload.MessageId, cancellationToken);
        if (message is null || payload.AttachmentIndex < 0 || payload.AttachmentIndex >= message.Attachments.Count)
        {
            logger.LogWarning("Image {AttachmentIndex} of message {MessageId} no longer exists", payload.AttachmentIndex, payload.MessageId);
            return;
        }

        Activity.Current?.SetTag("supporthub.conversation_id", message.ConversationId);
        Activity.Current?.SetTag("supporthub.message_id", message.Id);
        using var scope = logger.BeginScope(new Dictionary<string, object>
        {
            ["ConversationId"] = message.ConversationId,
            ["MessageId"] = message.Id,
            ["Channel"] = message.Channel.ToString()
        });

        var attachment = message.Attachments[payload.AttachmentIndex];
        if (attachment.DescribeStatus != ImageDescribeStatus.Pending)
        {
            // IMG-017: a duplicate job, or a retry after the result was saved.
            return;
        }

        var settings = imageOptions.Value;
        if (!_downloaders.TryGetValue(message.Channel, out var downloader))
        {
            await SkipAsync(message, payload.AttachmentIndex, attachment, $"{message.Channel} attachments can't be downloaded", cancellationToken);
            return;
        }

        MediaContent media;
        try
        {
            media = await downloader.DownloadAsync(attachment, settings.MaxDownloadBytes, cancellationToken);
        }
        catch (MediaTooLargeException ex)
        {
            await SkipAsync(message, payload.AttachmentIndex, attachment, ex.Message, cancellationToken);
            return;
        }

        var prepared = ImagePreparer.Prepare(media.Bytes, settings.MaxLongEdge);
        if (prepared is null)
        {
            await SkipAsync(message, payload.AttachmentIndex, attachment, "The file is not an image that can be read", cancellationToken);
            return;
        }

        // IMG-041: store first, so the operator can open the image even if the description fails.
        if (settings.StoreForOperators && !attachment.HasImage)
        {
            var now = clock.GetUtcNow().UtcDateTime;
            await images.SaveAsync(message.Id, payload.AttachmentIndex, new StoredImage(prepared.MimeType, prepared.Bytes),
                now, now.AddDays(settings.RetentionDays), cancellationToken);
            attachment = attachment with { HasImage = true };
            await messages.SetAttachmentAsync(message.Id, payload.AttachmentIndex, attachment, cancellationToken);
        }

        var customerTexts = await CustomerTextsAsync(message, cancellationToken);
        var ai = anthropicOptions.Value;
        var result = await claude.CompleteJsonAsync(
            "image_describe",
            ai.ResolvedVisionModel,
            ImagePrompts.System,
            ImagePrompts.UserContent(prepared.Bytes, prepared.MimeType, customerTexts),
            ImagePrompts.Schema,
            MaxTokens,
            ai.ResolvedVisionModelEffort,
            cancellationToken);

        var description = ImagePrompts.Read(result.Output);
        await messages.SetAttachmentAsync(message.Id, payload.AttachmentIndex, attachment with
        {
            DescribeStatus = ImageDescribeStatus.Done,
            Description = description.Description,
            DescriptionLanguage = description.Language,
            VisibleText = description.VisibleText,
            ImageKind = description.Kind,
            DescribedAt = clock.GetUtcNow().UtcDateTime,
            DescribeError = null
        }, cancellationToken);

        logger.LogInformation("Image {AttachmentIndex} of message {MessageId} described as {ImageKind} ({Width}×{Height})",
            payload.AttachmentIndex, message.Id, description.Kind, prepared.Width, prepared.Height);
    }

    /// <summary>IMG-016: after the last attempt the image is marked failed; drafts then show <c>[photo]</c>.</summary>
    public async Task OnDeadAsync(Job job, string error, CancellationToken cancellationToken)
    {
        var payload = JobQueue.ReadPayload<DescribeImagePayload>(job);
        var message = await messages.GetAsync(payload.MessageId, cancellationToken);
        if (message is null || payload.AttachmentIndex >= message.Attachments.Count)
        {
            return;
        }
        var attachment = message.Attachments[payload.AttachmentIndex];
        if (attachment.DescribeStatus == ImageDescribeStatus.Pending)
        {
            logger.LogError("Image {AttachmentIndex} of message {MessageId} could not be described: {Error}", payload.AttachmentIndex, message.Id, error);
            await messages.SetAttachmentAsync(message.Id, payload.AttachmentIndex,
                attachment with { DescribeStatus = ImageDescribeStatus.Failed, DescribeError = error }, cancellationToken);
        }
    }

    private async Task SkipAsync(Message message, int index, Attachment attachment, string reason, CancellationToken cancellationToken)
    {
        logger.LogInformation("Image {AttachmentIndex} of message {MessageId} skipped: {Reason}", index, message.Id, reason);
        await messages.SetAttachmentAsync(message.Id, index,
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
