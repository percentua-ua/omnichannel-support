using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;
using SupportHub.Common.Enums;
using SupportHub.Core.Inbox;
using SupportHub.Core.Integrations;
using SupportHub.Core.Jobs;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Repositories;

namespace SupportHub.IntegrationTests;

[Collection(MongoCollection.Name)]
public sealed class ConversationDeletionTests(MongoFixture mongo)
{
    private static readonly DateTime SentAt = new(2026, 11, 19, 9, 59, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static InboundMessage Message(string chatId, string messageId) => new(
        ChannelType.Telegram,
        ExternalChatId: chatId,
        ExternalMessageId: $"{chatId}:{messageId}",
        ChatTitle: "Invented Customer",
        Sender: new InboundSender(chatId, "Invented Customer", null),
        Text: "Where is my order?",
        Attachments: [],
        SentAt: SentAt);

    private static async Task<Conversation> ConversationOfAsync(TestApp app, string chatId) =>
        await app.Mongo.Conversations.Find(c => c.ExternalChatId == chatId).SingleAsync(Ct);

    [Fact]
    [Trait("Req", "INB-030")]
    public async Task Deleting_a_conversation_removes_everything_of_it_and_nothing_else()
    {
        await using var app = await mongo.CreateAppAsync();
        var ingest = app.Services.GetRequiredService<InboxIngestService>();
        await ingest.IngestAsync(Message("1", "1"), "{}", Ct);
        await ingest.IngestAsync(Message("1", "2"), "{}", Ct);
        await ingest.IngestAsync(Message("2", "1"), "{}", Ct);
        var deleted = await ConversationOfAsync(app, "1");
        var kept = await ConversationOfAsync(app, "2");
        var messageId = (await app.Mongo.Messages.Find(m => m.ConversationId == deleted.Id).FirstAsync(Ct)).Id;
        await app.Mongo.Drafts.InsertOneAsync(new Draft { ConversationId = deleted.Id, Status = DraftStatus.Pending, CreatedAt = SentAt }, cancellationToken: Ct);
        await app.Services.GetRequiredService<IAttachmentImageRepository>()
            .SaveAsync(messageId, 0, new StoredImage("image/jpeg", [1, 2, 3]), SentAt, SentAt.AddDays(7), Ct);
        var queue = app.Services.GetRequiredService<JobQueue>();
        await queue.EnqueueAsync(JobTypes.SendReply, new SendReplyPayload(messageId), null, Ct, conversationId: deleted.Id);
        await queue.EnqueueAsync(JobTypes.SendReply, new SendReplyPayload("invented"), null, Ct, conversationId: kept.Id);
        var running = await queue.EnqueueAsync(JobTypes.SendReply, new SendReplyPayload(messageId), null, Ct, conversationId: deleted.Id);
        await app.Mongo.Jobs.UpdateOneAsync(j => j.Id == running.Id, Builders<Job>.Update.Set(j => j.Status, JobStatus.Running), cancellationToken: Ct);

        Assert.True(await app.Services.GetRequiredService<ConversationDeletionService>().DeleteAsync(deleted.Id, Ct));

        Assert.Equal([kept.Id], (await app.Mongo.Conversations.Find(FilterDefinition<Conversation>.Empty).ToListAsync(Ct)).Select(c => c.Id));
        Assert.All(await app.Mongo.Messages.Find(FilterDefinition<Message>.Empty).ToListAsync(Ct), m => Assert.Equal(kept.Id, m.ConversationId));
        Assert.Equal(0, await app.Mongo.Drafts.CountDocumentsAsync(d => d.ConversationId == deleted.Id, cancellationToken: Ct));
        Assert.Equal(0, await app.Mongo.AttachmentImages.CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty, cancellationToken: Ct));
        Assert.Equal(1, await app.Mongo.RawEvents.CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty, cancellationToken: Ct));
        Assert.Equal(1, await app.Mongo.Contacts.CountDocumentsAsync(FilterDefinition<Contact>.Empty, cancellationToken: Ct));
        var jobs = await app.Mongo.Jobs.Find(FilterDefinition<Job>.Empty).ToListAsync(Ct);
        Assert.Equal(new[] { kept.Id, deleted.Id }.Order(StringComparer.Ordinal), jobs.Select(j => j.ConversationId).Order(StringComparer.Ordinal));
        Assert.Equal(running.Id, Assert.Single(jobs, j => j.ConversationId == deleted.Id).Id);
    }

    [Theory]
    [Trait("Req", "INB-030")]
    [InlineData("conversations", "contactId", "contactId")]
    [InlineData("jobs", "conversationId", "conversationId")]
    [InlineData("attachment_images", "messageId", "messageId")]
    [InlineData("messages", "conversationId", "conversation_sentAt")]
    [InlineData("drafts", "conversationId", "conversation_createdAt")]
    public async Task The_lookups_of_a_deletion_use_an_index(string collection, string field, string expectedIndex)
    {
        await using var app = await mongo.CreateAppAsync();
        var explain = new BsonDocument
        {
            ["explain"] = new BsonDocument { ["find"] = collection, ["filter"] = new BsonDocument(field, "invented-id") },
            ["verbosity"] = "queryPlanner"
        };

        var plan = await app.Mongo.Database.RunCommandAsync<BsonDocument>(explain, cancellationToken: Ct);

        Assert.Contains($"\"indexName\" : \"{expectedIndex}\"", plan["queryPlanner"]["winningPlan"].ToJson(), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "INB-030")]
    public async Task An_unknown_conversation_is_not_found()
    {
        await using var app = await mongo.CreateAppAsync();

        Assert.False(await app.Services.GetRequiredService<ConversationDeletionService>().DeleteAsync(ObjectId.GenerateNewId().ToString(), Ct));
    }

    [Fact]
    [Trait("Req", "INB-030")]
    public async Task A_reply_job_of_a_deleted_conversation_ends_without_sending_or_recreating_it()
    {
        await using var app = await mongo.CreateAppAsync();
        await app.Services.GetRequiredService<InboxIngestService>().IngestAsync(Message("1", "1"), "{}", Ct);
        var conversation = await ConversationOfAsync(app, "1");
        var messageId = (await app.Mongo.Messages.Find(m => m.ConversationId == conversation.Id).FirstAsync(Ct)).Id;
        var job = new Job { Id = ObjectId.GenerateNewId().ToString(), Type = JobTypes.SendReply, Payload = $$"""{"messageId":"{{messageId}}"}""" };
        await app.Services.GetRequiredService<ConversationDeletionService>().DeleteAsync(conversation.Id, Ct);

        var handler = app.Services.GetServices<IJobHandler>().Single(h => h.JobType == JobTypes.SendReply);
        await handler.HandleAsync(job, Ct);

        Assert.Equal(0, await app.Mongo.Conversations.CountDocumentsAsync(FilterDefinition<Conversation>.Empty, cancellationToken: Ct));
        Assert.Equal(0, await app.Mongo.Messages.CountDocumentsAsync(FilterDefinition<Message>.Empty, cancellationToken: Ct));
    }

    [Fact]
    [Trait("Req", "INB-030")]
    public async Task The_customer_writing_again_starts_a_fresh_conversation()
    {
        await using var app = await mongo.CreateAppAsync();
        var ingest = app.Services.GetRequiredService<InboxIngestService>();
        await ingest.IngestAsync(Message("1", "1"), "{}", Ct);
        var first = await ConversationOfAsync(app, "1");
        await app.Services.GetRequiredService<ConversationDeletionService>().DeleteAsync(first.Id, Ct);

        Assert.Equal(IngestResult.Stored, await ingest.IngestAsync(Message("1", "2"), "{}", Ct));

        var second = await ConversationOfAsync(app, "1");
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(1, second.UnreadCount);
        Assert.Equal(1, await app.Mongo.Messages.CountDocumentsAsync(FilterDefinition<Message>.Empty, cancellationToken: Ct));
    }
}
