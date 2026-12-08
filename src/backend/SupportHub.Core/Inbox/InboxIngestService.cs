using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SupportHub.Common.Enums;
using SupportHub.Common.Extensions;
using SupportHub.Common.Observability;
using SupportHub.Core.Ai;
using SupportHub.Core.Images;
using SupportHub.Core.Integrations;
using SupportHub.Core.Jobs;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Repositories;
using SupportHub.DataLayer.Transactions;

namespace SupportHub.Core.Inbox;

/// <summary>Stores an inbound message with its contact, conversation and raw payload in one transaction.</summary>
public sealed class InboxIngestService(
    IUnitOfWork unitOfWork,
    IContactRepository contacts,
    IConversationRepository conversations,
    IMessageRepository messages,
    IRawEventRepository rawEvents,
    JobQueue jobs,
    IOptions<InboxOptions> options,
    IOptions<ImageOptions> imageOptions,
    IOptions<AnthropicOptions> anthropicOptions,
    TimeProvider clock,
    ILogger<InboxIngestService> logger)
{
    private const int PreviewLength = 200;

    private bool DescribeImages => imageOptions.Value.Enabled && anthropicOptions.Value.IsEnabled;

    /// <param name="rawJson">The channel payload as received (a JSON object), kept for debugging.</param>
    public async Task<IngestResult> IngestAsync(InboundMessage inbound, string rawJson, CancellationToken cancellationToken)
    {
        using var activity = Telemetry.Source.StartActivity("inbox.ingest");
        activity?.SetTag("supporthub.channel", inbound.Channel.ToString());

        if (await messages.ExistsAsync(inbound.Channel, inbound.ExternalMessageId, cancellationToken))
        {
            activity?.SetTag("supporthub.duplicate", true);
            return IngestResult.Duplicate;
        }

        Conversation conversation;
        Message message;
        try
        {
            (conversation, message) = await unitOfWork.InTransactionAsync(async (session, ct) =>
            {
                var now = clock.GetUtcNow().UtcDateTime;
                var identity = new ContactIdentity(inbound.Channel, inbound.Sender.ExternalId, inbound.Sender.Username);
                var contact = await contacts.UpsertByIdentityAsync(identity, inbound.Sender.DisplayName, now, session, ct);
                var stored = await conversations.UpsertForInboundAsync(new InboundActivity(
                    inbound.Channel,
                    inbound.ExternalChatId,
                    contact.Id,
                    inbound.ChatTitle,
                    inbound.SentAt,
                    Preview(inbound),
                    now,
                    DraftDueAt: now.Add(options.Value.DraftDebounce),
                    DraftTraceParent: Telemetry.CurrentTraceParent()), session, ct);

                var rawEventId = await rawEvents.InsertAsync(inbound.Channel, rawJson, now, session, ct);
                var (attachments, toDescribe) = DescribeImages
                    ? ImageAttachments.MarkForDescription(inbound.Attachments, imageOptions.Value.MaxPerMessage)
                    : ([.. inbound.Attachments], []);
                var inserted = new Message
                {
                    ConversationId = stored.Id,
                    Channel = inbound.Channel,
                    ExternalId = inbound.ExternalMessageId,
                    Direction = MessageDirection.Inbound,
                    AuthorType = AuthorType.Customer,
                    AuthorId = contact.Id,
                    Text = inbound.Text,
                    Attachments = attachments,
                    SentAt = inbound.SentAt,
                    CreatedAt = now,
                    DeliveryStatus = DeliveryStatus.Sent,
                    RawEventId = rawEventId
                };
                await messages.InsertAsync(inserted, session, ct);

                // IMG-001: one job per image, in the same transaction as the message.
                foreach (var index in toDescribe)
                {
                    await jobs.EnqueueAsync(JobTypes.DescribeImage, new DescribeImagePayload(inserted.Id, index), session, ct,
                        DescribeImageJobHandler.MaxAttempts, conversationId: stored.Id);
                }
                return (stored, inserted);
            }, cancellationToken);
        }
        catch (DuplicateKeyException)
        {
            activity?.SetTag("supporthub.duplicate", true);
            logger.LogDebug("Duplicate delivery of {Channel} message {ExternalId}", inbound.Channel, inbound.ExternalMessageId);
            return IngestResult.Duplicate;
        }

        activity?.SetTag("supporthub.conversation_id", conversation.Id);
        activity?.SetTag("supporthub.message_id", message.Id);
        logger.LogInformation("Inbound {Channel} message {MessageId} stored in conversation {ConversationId}",
            inbound.Channel.ToString(), message.Id, conversation.Id);
        return IngestResult.Stored;
    }

    private static string Preview(InboundMessage inbound)
    {
        var text = inbound.Text.Length > 0
            ? inbound.Text
            : string.Join(", ", inbound.Attachments.Select(a => $"[{a.Type}]"));
        return text.Truncate(PreviewLength);
    }
}
