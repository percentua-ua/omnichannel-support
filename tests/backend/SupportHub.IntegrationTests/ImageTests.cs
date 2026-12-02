using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using SupportHub.Common.Dtos;
using SupportHub.Common.Enums;
using SupportHub.Core.Inbox;
using SupportHub.Core.Integrations;
using SupportHub.Core.Jobs;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Mongo;
using SupportHub.DataLayer.Repositories;

namespace SupportHub.IntegrationTests;

[Collection(MongoCollection.Name)]
public sealed class ImageTests(MongoFixture mongo)
{
    private static readonly DateTime SentAt = new(2026, 11, 19, 9, 59, 0, DateTimeKind.Utc);

    private static InboundMessage PhotoMessage(params Attachment[] attachments) => new(
        ChannelType.Telegram,
        ExternalChatId: "1",
        ExternalMessageId: "1:5",
        ChatTitle: "Olena K",
        Sender: new InboundSender("1", "Olena K", null),
        Text: "it came like this",
        Attachments: attachments,
        SentAt: SentAt);

    private Task<TestApp> AppAsync(bool imagesEnabled) => mongo.CreateAppAsync(settings =>
    {
        settings["Tenants:test:Images:Enabled"] = imagesEnabled ? "true" : "false";
        settings["Tenants:test:Anthropic:ApiKey"] = "test";
    });

    [Fact]
    [Trait("Req", "IMG-001")]
    public async Task Photo_is_marked_pending_and_gets_one_describe_job()
    {
        await using var app = await AppAsync(imagesEnabled: true);
        var ct = TestContext.Current.CancellationToken;

        await app.Services.GetRequiredService<InboxIngestService>().IngestAsync(
            PhotoMessage(new Attachment("photo", "large", "image/jpeg", null), new Attachment("document", "d1", "application/pdf", "a.pdf")), "{}", ct);

        var message = await app.Mongo.Messages.Find(FilterDefinition<Message>.Empty).SingleAsync(ct);
        Assert.Equal(ImageDescribeStatus.Pending, message.Attachments[0].DescribeStatus);
        Assert.Null(message.Attachments[1].DescribeStatus);
        var job = await app.Mongo.Jobs.Find(j => j.Type == JobTypes.DescribeImage).SingleAsync(ct);
        Assert.Contains(message.Id, job.Payload, StringComparison.Ordinal);
        Assert.Equal(3, job.MaxAttempts);
    }

    [Fact]
    [Trait("Req", "IMG-001")]
    public async Task Nothing_is_queued_when_images_are_off()
    {
        await using var app = await AppAsync(imagesEnabled: false);
        var ct = TestContext.Current.CancellationToken;

        await app.Services.GetRequiredService<InboxIngestService>().IngestAsync(PhotoMessage(new Attachment("photo", "large", "image/jpeg", null)), "{}", ct);

        var message = await app.Mongo.Messages.Find(FilterDefinition<Message>.Empty).SingleAsync(ct);
        Assert.Null(message.Attachments[0].DescribeStatus);
        Assert.Equal(0, await app.Mongo.Jobs.CountDocumentsAsync(j => j.Type == JobTypes.DescribeImage, cancellationToken: ct));
    }

    [Fact]
    [Trait("Req", "IMG-015")]
    [Trait("Req", "IMG-030")]
    public async Task Description_fields_are_stored_on_the_attachment()
    {
        await using var app = await AppAsync(imagesEnabled: true);
        var ct = TestContext.Current.CancellationToken;
        await app.Services.GetRequiredService<InboxIngestService>().IngestAsync(PhotoMessage(new Attachment("photo", "large", "image/jpeg", null)), "{}", ct);
        var messages = app.Services.GetRequiredService<IMessageRepository>();
        var message = await app.Mongo.Messages.Find(FilterDefinition<Message>.Empty).SingleAsync(ct);

        await messages.SetAttachmentAsync(message.Id, 0, message.Attachments[0] with
        {
            DescribeStatus = ImageDescribeStatus.Done,
            Description = "Cracked cap",
            DescriptionLanguage = "en",
            VisibleText = "Hydra Serum",
            ImageKind = "damage_photo",
            DescribedAt = SentAt,
            HasImage = true
        }, ct);

        var stored = (await app.Services.GetRequiredService<InboxQueries>().ListMessagesAsync(message.ConversationId, null, 10, ct)).Single().Attachments[0];
        Assert.Equal(("photo", "large"), (stored.Type, stored.ExternalFileId));
        Assert.Equal((ImageDescribeStatus.Done, "Cracked cap", "Hydra Serum", "damage_photo", true),
            (stored.DescribeStatus, stored.Description, stored.VisibleText, stored.ImageKind, stored.HasImage));
    }

    [Fact]
    [Trait("Req", "IMG-042")]
    public async Task Stored_image_is_served_until_it_expires()
    {
        await using var app = await AppAsync(imagesEnabled: true);
        var ct = TestContext.Current.CancellationToken;
        var images = app.Services.GetRequiredService<IAttachmentImageRepository>();
        var queries = app.Services.GetRequiredService<InboxQueries>();
        var now = app.Clock.GetUtcNow().UtcDateTime;

        await images.SaveAsync("6740a1b2c3d4e5f601234567", 0, new StoredImage("image/jpeg", [1, 2, 3]), now, now.AddDays(7), ct);

        var image = await queries.GetAttachmentImageAsync("6740a1b2c3d4e5f601234567", 0, ct);
        Assert.Equal("image/jpeg", image?.MimeType);
        Assert.Equal([1, 2, 3], image?.Bytes);
        Assert.Null(await queries.GetAttachmentImageAsync("6740a1b2c3d4e5f601234567", 1, ct));

        app.Clock.Advance(TimeSpan.FromDays(8));
        Assert.Null(await queries.GetAttachmentImageAsync("6740a1b2c3d4e5f601234567", 0, ct));
    }

    [Fact]
    [Trait("Req", "IMG-031")]
    public async Task Finished_description_is_pushed_as_a_message_change()
    {
        await using var app = await AppAsync(imagesEnabled: true);
        var ct = TestContext.Current.CancellationToken;
        await app.Services.GetRequiredService<InboxIngestService>().IngestAsync(PhotoMessage(new Attachment("photo", "large", "image/jpeg", null)), "{}", ct);
        var message = await app.Mongo.Messages.Find(FilterDefinition<Message>.Empty).SingleAsync(ct);

        using var watching = CancellationTokenSource.CreateLinkedTokenSource(ct);
        watching.CancelAfter(TimeSpan.FromSeconds(20));
        var changed = new TaskCompletionSource<InboxChangeDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        var feed = app.Services.GetRequiredService<IInboxChangeFeed>().WatchAsync((change, _) =>
        {
            if (change.Entity == "message" && change.Id == message.Id)
            {
                changed.TrySetResult(change);
            }
            return Task.CompletedTask;
        }, watching.Token);

        // The change stream opens asynchronously; keep updating until the change arrives.
        var messages = app.Services.GetRequiredService<IMessageRepository>();
        while (!changed.Task.IsCompleted && !watching.IsCancellationRequested)
        {
            await messages.SetAttachmentAsync(message.Id, 0, message.Attachments[0] with { DescribeStatus = ImageDescribeStatus.Done, Description = "A parcel" }, ct);
            await Task.WhenAny(changed.Task, Task.Delay(500, ct));
        }

        var change = await changed.Task;
        Assert.Equal(message.ConversationId, change.ConversationId);
        await watching.CancelAsync();
        await feed;
    }
}
