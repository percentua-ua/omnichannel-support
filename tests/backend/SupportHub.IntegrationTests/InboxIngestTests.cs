using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;
using SupportHub.Common.Enums;
using SupportHub.Core.Inbox;
using SupportHub.Core.Integrations;
using SupportHub.DataLayer.Entities;

namespace SupportHub.IntegrationTests;

[Collection(MongoCollection.Name)]
public sealed class InboxIngestTests(MongoFixture mongo)
{
    private static readonly DateTime SentAt = new(2026, 11, 19, 9, 59, 0, DateTimeKind.Utc);

    private static InboundMessage TelegramMessage(string messageId, string text = "Where is my order?", DateTime? sentAt = null) => new(
        ChannelType.Telegram,
        ExternalChatId: "1",
        ExternalMessageId: $"1:{messageId}",
        ChatTitle: "Olena K",
        Sender: new InboundSender("1", "Olena K", "olena_k"),
        Text: text,
        Attachments: [],
        SentAt: sentAt ?? SentAt);

    [Fact]
    [Trait("Req", "INB-001")]
    [Trait("Req", "INB-003")]
    public async Task First_message_creates_contact_and_waiting_conversation()
    {
        await using var app = await mongo.CreateAppAsync();
        var ct = TestContext.Current.CancellationToken;

        var result = await app.Services.GetRequiredService<InboxIngestService>().IngestAsync(TelegramMessage("5"), "{}", ct);

        Assert.Equal(IngestResult.Stored, result);
        Assert.Equal(1, await app.Mongo.Contacts.CountDocumentsAsync(FilterDefinition<Contact>.Empty, cancellationToken: ct));
        var conversation = await app.Mongo.Conversations.Find(FilterDefinition<Conversation>.Empty).SingleAsync(ct);
        Assert.Equal(ConversationStatus.WaitingOperator, conversation.Status);
        Assert.Equal(1, conversation.UnreadCount);
        Assert.Equal("Where is my order?", conversation.LastMessagePreview);
        Assert.Equal(app.Clock.GetUtcNow().UtcDateTime.AddSeconds(5), conversation.DraftDueAt);
        Assert.Equal(1, await app.Mongo.RawEvents.CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty, cancellationToken: ct));
    }

    [Fact]
    [Trait("Req", "INB-002")]
    public async Task Duplicate_delivery_is_ignored()
    {
        await using var app = await mongo.CreateAppAsync();
        var ct = TestContext.Current.CancellationToken;
        var ingest = app.Services.GetRequiredService<InboxIngestService>();

        await ingest.IngestAsync(TelegramMessage("5"), "{}", ct);
        var second = await ingest.IngestAsync(TelegramMessage("5"), "{}", ct);

        Assert.Equal(IngestResult.Duplicate, second);
        Assert.Equal(1, await app.Mongo.Messages.CountDocumentsAsync(FilterDefinition<Message>.Empty, cancellationToken: ct));
        var conversation = await app.Mongo.Conversations.Find(FilterDefinition<Conversation>.Empty).SingleAsync(ct);
        Assert.Equal(1, conversation.UnreadCount);
    }

    [Fact]
    [Trait("Req", "INB-003")]
    public async Task Older_message_arriving_late_keeps_the_newer_preview()
    {
        await using var app = await mongo.CreateAppAsync();
        var ct = TestContext.Current.CancellationToken;
        var ingest = app.Services.GetRequiredService<InboxIngestService>();

        await ingest.IngestAsync(TelegramMessage("6", "Order #1042", SentAt.AddSeconds(30)), "{}", ct);
        await ingest.IngestAsync(TelegramMessage("5", "Hi", SentAt), "{}", ct);

        var conversation = await app.Mongo.Conversations.Find(FilterDefinition<Conversation>.Empty).SingleAsync(ct);
        Assert.Equal("Order #1042", conversation.LastMessagePreview);
        Assert.Equal(SentAt.AddSeconds(30), conversation.LastMessageAt);
        Assert.Equal(2, conversation.UnreadCount);
    }
}
