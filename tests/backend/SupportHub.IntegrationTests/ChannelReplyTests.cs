using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MongoDB.Driver;
using SupportHub.Common.Enums;
using SupportHub.Core.Inbox;
using SupportHub.Core.Integrations;
using SupportHub.Core.Jobs;
using SupportHub.DataLayer.Entities;
using SupportHub.Integrations.Viber;
using SupportHub.Integrations.WhatsApp;

namespace SupportHub.IntegrationTests;

/// <summary>Reply window, templates and permanent send failures against MongoDB with stubbed channel APIs.</summary>
[Collection(MongoCollection.Name)]
public sealed class ChannelReplyTests(MongoFixture mongo)
{
    private const string TemplatesJson = """
        { "data": [{ "name": "order_update", "language": "uk", "status": "APPROVED",
                     "components": [{ "type": "BODY", "text": "Hi {{1}}, order {{2}} is on its way" }] }] }
        """;

    private static Task<TestApp> WhatsAppAppAsync(MongoFixture mongo, Func<HttpRequestMessage, (HttpStatusCode, string)> graph) =>
        mongo.CreateAppAsync(
            settings =>
            {
                settings["Tenants:test:WhatsApp:AccessToken"] = "wa-token";
                settings["Tenants:test:WhatsApp:PhoneNumberId"] = "106540352242922";
                settings["Tenants:test:WhatsApp:BusinessAccountId"] = "WABA";
                settings["Tenants:test:Meta:AppSecret"] = "invented-app-secret";
                settings["Tenants:test:Meta:VerifyToken"] = "invented-verify";
            },
            services => services.AddHttpClient<WhatsAppClient>().ConfigurePrimaryHttpMessageHandler(() => new StubHttpHandler(graph)));

    private static (HttpStatusCode, string) TemplatesOr(HttpRequestMessage request, (HttpStatusCode, string) send) =>
        request.Method == HttpMethod.Get ? (HttpStatusCode.OK, TemplatesJson) : send;

    private static async Task<Conversation> CustomerWroteAsync(TestApp app, ChannelType channel, TimeSpan ago)
    {
        var sentAt = app.Clock.GetUtcNow().UtcDateTime - ago;
        var inbound = new InboundMessage(channel, "380501112233", $"in:{Guid.NewGuid():N}", "Olena",
            new InboundSender("380501112233", "Olena", null), "Where is my order?", [], sentAt);
        await app.Services.GetRequiredService<InboxIngestService>().IngestAsync(inbound, "{}", TestContext.Current.CancellationToken);
        return await app.Mongo.Conversations.Find(x => x.Channel == channel).SingleAsync(TestContext.Current.CancellationToken);
    }

    private static Task<bool> RunNextJobAsync(TestApp app) =>
        app.Services.GetServices<IHostedService>().OfType<JobWorker>().Single().RunNextAsync(TestContext.Current.CancellationToken);

    private static Task<Message> OutboundAsync(TestApp app) =>
        app.Mongo.Messages.Find(x => x.Direction == MessageDirection.Outbound).SingleAsync(TestContext.Current.CancellationToken);

    private static Task<long> CountAsync<T>(IMongoCollection<T> collection) =>
        collection.CountDocumentsAsync(FilterDefinition<T>.Empty, cancellationToken: TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Req", "CHN-027")]
    public async Task One_webhook_with_two_messages_stores_both()
    {
        await using var app = await WhatsAppAppAsync(mongo, _ => (HttpStatusCode.OK, "{}"));
        using var payload = JsonDocument.Parse("""
            { "object": "whatsapp_business_account", "entry": [{ "id": "WABA", "changes": [{ "field": "messages", "value": {
                "metadata": { "phone_number_id": "106540352242922" },
                "contacts": [{ "profile": { "name": "Olena" }, "wa_id": "380501112233" }],
                "messages": [
                  { "from": "380501112233", "id": "wamid.1", "timestamp": "1795600000", "type": "text", "text": { "body": "Hi" } },
                  { "from": "380501112233", "id": "wamid.2", "timestamp": "1795600001", "type": "text", "text": { "body": "Order #1042?" } }
                ] } }] }] }
            """);

        await app.Services.GetRequiredService<WhatsAppWebhookProcessor>()
            .ProcessAsync(payload.RootElement, payload.RootElement.GetRawText(), TestContext.Current.CancellationToken);

        Assert.Equal(2, await CountAsync(app.Mongo.Messages));
        Assert.Equal(1, await CountAsync(app.Mongo.Conversations));
    }

    [Fact]
    [Trait("Req", "CHN-032")]
    public async Task Location_message_is_previewed_by_its_type()
    {
        await using var app = await WhatsAppAppAsync(mongo, _ => (HttpStatusCode.OK, "{}"));
        using var payload = JsonDocument.Parse("""
            { "object": "whatsapp_business_account", "entry": [{ "id": "WABA", "changes": [{ "field": "messages", "value": {
                "metadata": { "phone_number_id": "106540352242922" },
                "messages": [{ "from": "380501112233", "id": "wamid.L", "timestamp": "1795600000", "type": "location",
                               "location": { "latitude": 50.45, "longitude": 30.52 } }] } }] }] }
            """);

        await app.Services.GetRequiredService<WhatsAppWebhookProcessor>()
            .ProcessAsync(payload.RootElement, payload.RootElement.GetRawText(), TestContext.Current.CancellationToken);

        var conversation = await app.Mongo.Conversations.Find(FilterDefinition<Conversation>.Empty).SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal("[location]", conversation.LastMessagePreview);
        Assert.Equal("+380501112233", conversation.Title);
    }

    [Fact]
    [Trait("Req", "CHN-062")]
    public async Task Manual_reply_outside_the_whatsapp_window_is_rejected()
    {
        await using var app = await WhatsAppAppAsync(mongo, _ => (HttpStatusCode.OK, "{}"));
        var conversation = await CustomerWroteAsync(app, ChannelType.WhatsApp, TimeSpan.FromHours(25));

        var result = await app.Services.GetRequiredService<ReplyService>().SendManualAsync(conversation.Id, "Hello", TestContext.Current.CancellationToken);

        Assert.Equal(ReplyOutcome.WindowClosed, result.Outcome);
        Assert.Equal(1, await CountAsync(app.Mongo.Messages));
        Assert.Equal(0, await CountAsync(app.Mongo.Jobs));
    }

    [Fact]
    [Trait("Req", "CHN-062")]
    public async Task Draft_approval_outside_the_whatsapp_window_leaves_the_draft_pending()
    {
        await using var app = await WhatsAppAppAsync(mongo, _ => (HttpStatusCode.OK, "{}"));
        var ct = TestContext.Current.CancellationToken;
        var conversation = await CustomerWroteAsync(app, ChannelType.WhatsApp, TimeSpan.FromHours(25));
        var draft = new Draft { ConversationId = conversation.Id, Text = "Your order ships today.", Status = DraftStatus.Pending };
        await app.Mongo.Drafts.InsertOneAsync(draft, cancellationToken: ct);

        var result = await app.Services.GetRequiredService<ReplyService>().ApproveDraftAsync(draft.Id, null, ct);

        Assert.Equal(ReplyOutcome.WindowClosed, result.Outcome);
        Assert.Equal(DraftStatus.Pending, (await app.Mongo.Drafts.Find(x => x.Id == draft.Id).SingleAsync(ct)).Status);
    }

    [Fact]
    [Trait("Req", "CHN-063")]
    [Trait("Req", "CHN-064")]
    public async Task Reply_whose_window_closed_before_sending_fails_after_one_attempt()
    {
        await using var app = await WhatsAppAppAsync(mongo, _ => (HttpStatusCode.OK, """{ "messages": [{ "id": "wamid.OUT" }] }"""));
        var conversation = await CustomerWroteAsync(app, ChannelType.WhatsApp, TimeSpan.FromHours(23));
        await app.Services.GetRequiredService<ReplyService>().SendManualAsync(conversation.Id, "Hello", TestContext.Current.CancellationToken);
        app.Clock.Advance(TimeSpan.FromHours(2));

        Assert.True(await RunNextJobAsync(app));

        var message = await OutboundAsync(app);
        Assert.Equal(DeliveryStatus.Failed, message.DeliveryStatus);
        Assert.Equal("The messaging window closed before the message was sent.", message.DeliveryError);
        var job = await app.Mongo.Jobs.Find(FilterDefinition<Job>.Empty).SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(JobStatus.Dead, job.Status);
        Assert.Equal(1, job.Attempts);
    }

    [Fact]
    [Trait("Req", "CHN-036")]
    [Trait("Req", "CHN-064")]
    public async Task Re_engagement_error_from_whatsapp_fails_after_one_attempt()
    {
        await using var app = await WhatsAppAppAsync(mongo,
            _ => (HttpStatusCode.BadRequest, """{ "error": { "code": 131047, "message": "Re-engagement message" } }"""));
        var conversation = await CustomerWroteAsync(app, ChannelType.WhatsApp, TimeSpan.FromHours(1));
        await app.Services.GetRequiredService<ReplyService>().SendManualAsync(conversation.Id, "Hello", TestContext.Current.CancellationToken);

        await RunNextJobAsync(app);

        Assert.Equal(DeliveryStatus.Failed, (await OutboundAsync(app)).DeliveryStatus);
        Assert.False(await RunNextJobAsync(app));
    }

    [Fact]
    [Trait("Req", "CHN-056")]
    public async Task Viber_receiver_not_subscribed_fails_after_one_attempt()
    {
        await using var app = await mongo.CreateAppAsync(
            settings => settings["Tenants:test:Viber:AuthToken"] = "viber-token",
            services => services.AddHttpClient<ViberClient>().ConfigurePrimaryHttpMessageHandler(() =>
                new StubHttpHandler(_ => (HttpStatusCode.OK, """{ "status": 6, "status_message": "notSubscribed" }"""))));
        var conversation = await CustomerWroteAsync(app, ChannelType.Viber, TimeSpan.FromDays(30));
        await app.Services.GetRequiredService<ReplyService>().SendManualAsync(conversation.Id, "Hello", TestContext.Current.CancellationToken);

        await RunNextJobAsync(app);

        var message = await OutboundAsync(app);
        Assert.Equal(DeliveryStatus.Failed, message.DeliveryStatus);
        Assert.Contains("notSubscribed", message.DeliveryError, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "CHN-034")]
    [Trait("Req", "CHN-065")]
    public async Task Template_is_queued_with_the_rendered_body_in_any_window()
    {
        await using var app = await WhatsAppAppAsync(mongo, r => TemplatesOr(r, (HttpStatusCode.OK, """{ "messages": [{ "id": "wamid.OUT" }] }""")));
        var conversation = await CustomerWroteAsync(app, ChannelType.WhatsApp, TimeSpan.FromDays(3));

        var result = await app.Services.GetRequiredService<ReplyService>()
            .SendTemplateAsync(conversation.Id, "order_update", "uk", ["Olena", "#1042"], TestContext.Current.CancellationToken);

        Assert.Equal(ReplyOutcome.Queued, result.Outcome);
        var message = await OutboundAsync(app);
        Assert.Equal("Hi Olena, order #1042 is on its way", message.Text);
        Assert.Equal(DeliveryStatus.Pending, message.DeliveryStatus);
        Assert.NotNull(message.Template);
        Assert.Equal(("order_update", "uk"), (message.Template.Name, message.Template.Language));
        Assert.Equal(["Olena", "#1042"], message.Template.Parameters);
        var job = await app.Mongo.Jobs.Find(FilterDefinition<Job>.Empty).SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(JobTypes.SendReply, job.Type);

        await RunNextJobAsync(app);

        Assert.Equal(DeliveryStatus.Sent, (await OutboundAsync(app)).DeliveryStatus);
    }

    [Fact]
    [Trait("Req", "CHN-066")]
    public async Task Template_for_a_non_whatsapp_conversation_is_rejected()
    {
        await using var app = await WhatsAppAppAsync(mongo, r => TemplatesOr(r, (HttpStatusCode.OK, "{}")));
        var conversation = await CustomerWroteAsync(app, ChannelType.Instagram, TimeSpan.FromHours(1));

        var result = await app.Services.GetRequiredService<ReplyService>()
            .SendTemplateAsync(conversation.Id, "order_update", "uk", ["Olena", "#1042"], TestContext.Current.CancellationToken);

        Assert.Equal(ReplyOutcome.InvalidTemplate, result.Outcome);
    }

    [Fact]
    [Trait("Req", "CHN-066")]
    public async Task Template_with_the_wrong_number_of_parameters_is_rejected()
    {
        await using var app = await WhatsAppAppAsync(mongo, r => TemplatesOr(r, (HttpStatusCode.OK, "{}")));
        var conversation = await CustomerWroteAsync(app, ChannelType.WhatsApp, TimeSpan.FromHours(1));

        var result = await app.Services.GetRequiredService<ReplyService>()
            .SendTemplateAsync(conversation.Id, "order_update", "uk", ["Olena"], TestContext.Current.CancellationToken);

        Assert.Equal(ReplyOutcome.InvalidTemplate, result.Outcome);
        Assert.Equal(0, await CountAsync(app.Mongo.Jobs));
    }
}
