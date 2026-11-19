using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;
using SupportHub.Core.Channels;
using SupportHub.Core.Domain;
using SupportHub.Infrastructure.Mongo;

namespace SupportHub.Infrastructure.Inbox;

public enum IngestResult
{
    Stored,
    Duplicate
}

/// <summary>Stores an inbound message with its contact, conversation and raw payload in one transaction.</summary>
public sealed class InboxIngestService(
    MongoContext context,
    IOptions<InboxOptions> options,
    TimeProvider clock,
    ILogger<InboxIngestService> logger)
{
    private const int PreviewLength = 200;

    public async Task<IngestResult> IngestAsync(InboundMessage inbound, BsonDocument rawPayload, CancellationToken cancellationToken)
    {
        var alreadyStored = await context.Messages
            .Find(x => x.Channel == inbound.Channel && x.ExternalId == inbound.ExternalMessageId)
            .AnyAsync(cancellationToken);
        if (alreadyStored)
        {
            return IngestResult.Duplicate;
        }

        try
        {
            await context.InTransactionAsync(async (session, ct) =>
            {
                var now = clock.GetUtcNow().UtcDateTime;
                var contact = await UpsertContactAsync(session, inbound, now, ct);
                var conversation = await UpsertConversationAsync(session, inbound, contact.Id, now, ct);

                var rawEventId = ObjectId.GenerateNewId();
                await context.RawEvents.InsertOneAsync(session, new BsonDocument
                {
                    ["_id"] = rawEventId,
                    ["channel"] = inbound.Channel.ToString(),
                    ["receivedAt"] = now,
                    ["payload"] = rawPayload
                }, cancellationToken: ct);

                await context.Messages.InsertOneAsync(session, new Message
                {
                    ConversationId = conversation.Id,
                    Channel = inbound.Channel,
                    ExternalId = inbound.ExternalMessageId,
                    Direction = MessageDirection.Inbound,
                    AuthorType = AuthorType.Customer,
                    AuthorId = contact.Id,
                    Text = inbound.Text,
                    Attachments = [.. inbound.Attachments],
                    SentAt = inbound.SentAt,
                    CreatedAt = now,
                    DeliveryStatus = DeliveryStatus.Sent,
                    RawEventId = rawEventId.ToString()
                }, cancellationToken: ct);

                return true;
            }, cancellationToken);
        }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            logger.LogDebug("Duplicate delivery of {Channel} message {ExternalId}", inbound.Channel, inbound.ExternalMessageId);
            return IngestResult.Duplicate;
        }

        return IngestResult.Stored;
    }

    private Task<Contact> UpsertContactAsync(IClientSessionHandle session, InboundMessage inbound, DateTime now, CancellationToken ct)
    {
        var identity = new ContactIdentity(inbound.Channel, inbound.Sender.ExternalId, inbound.Sender.Username);
        var filter = Builders<Contact>.Filter.ElemMatch(
            x => x.Identities,
            i => i.Channel == identity.Channel && i.ExternalId == identity.ExternalId);
        var update = Builders<Contact>.Update
            .SetOnInsert(x => x.Identities, [identity])
            .SetOnInsert(x => x.CreatedAt, now)
            .Set(x => x.DisplayName, inbound.Sender.DisplayName)
            .Set(x => x.UpdatedAt, now);

        return context.Contacts.FindOneAndUpdateAsync(session, filter, update, new FindOneAndUpdateOptions<Contact>
        {
            IsUpsert = true,
            ReturnDocument = ReturnDocument.After
        }, ct);
    }

    private Task<Conversation> UpsertConversationAsync(
        IClientSessionHandle session, InboundMessage inbound, string contactId, DateTime now, CancellationToken ct)
    {
        var filter = Builders<Conversation>.Filter.Eq(x => x.Channel, inbound.Channel)
                     & Builders<Conversation>.Filter.Eq(x => x.ExternalChatId, inbound.ExternalChatId);
        var update = Builders<Conversation>.Update
            .SetOnInsert(x => x.ContactId, contactId)
            .SetOnInsert(x => x.CreatedAt, now)
            .Set(x => x.Title, inbound.ChatTitle)
            .Set(x => x.Status, ConversationStatus.WaitingAgent)
            .Max(x => x.LastMessageAt, inbound.SentAt)
            .Max(x => x.LastInboundAt, inbound.SentAt)
            .Set(x => x.LastMessagePreview, Preview(inbound))
            .Inc(x => x.UnreadCount, 1)
            .Set(x => x.DraftDueAt, now.Add(options.Value.DraftDebounce));

        return context.Conversations.FindOneAndUpdateAsync(session, filter, update, new FindOneAndUpdateOptions<Conversation>
        {
            IsUpsert = true,
            ReturnDocument = ReturnDocument.After
        }, ct);
    }

    private static string Preview(InboundMessage inbound)
    {
        var text = inbound.Text.Length > 0
            ? inbound.Text
            : string.Join(", ", inbound.Attachments.Select(a => $"[{a.Type}]"));
        return text.Length <= PreviewLength ? text : text[..PreviewLength];
    }
}
