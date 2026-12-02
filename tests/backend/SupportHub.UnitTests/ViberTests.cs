using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SupportHub.Common.Enums;
using SupportHub.Core;
using SupportHub.Core.Integrations;
using SupportHub.DataLayer;
using SupportHub.DataLayer.Entities;
using SupportHub.Integrations;
using SupportHub.Integrations.Viber;

namespace SupportHub.UnitTests;

public sealed class ViberTests
{
    private static JsonElement Callback(string message) => JsonDocument.Parse($$"""
        {
          "event": "message",
          "timestamp": 1795600000000,
          "message_token": 5741311803571721087,
          "sender": { "id": "01234567890A=", "name": "Taras", "language": "uk" },
          "message": {{message}}
        }
        """).RootElement;

    /// <summary>The Viber adapter from the real service registration, with HTTP answered by <paramref name="handler"/>.</summary>
    private static IChannelAdapter Adapter(StubHttpHandler handler)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Mongo:ConnectionString"] = "mongodb://localhost:1",
            ["Viber:AuthToken"] = "viber-token",
            ["Viber:SenderName"] = "Aroma Lane"
        }).Build();
        var services = new ServiceCollection().AddLogging().AddDataLayer(configuration).AddCore(configuration).AddIntegrations(configuration);
        services.AddHttpClient<ViberClient>().ConfigurePrimaryHttpMessageHandler(() => handler);
        return services.BuildServiceProvider().GetServices<IChannelAdapter>().Single(a => a.Channel == ChannelType.Viber);
    }

    [Fact]
    [Trait("Req", "CHN-051")]
    public void Non_message_events_are_ignored()
    {
        Assert.Null(ViberEventMapper.Map(JsonDocument.Parse("""{ "event": "webhook", "timestamp": 1795600000000 }""").RootElement));
        Assert.Null(ViberEventMapper.Map(JsonDocument.Parse("""{ "event": "seen", "user_id": "01234567890A=" }""").RootElement));
    }

    [Fact]
    [Trait("Req", "CHN-052")]
    public void Message_uses_message_token_sender_id_and_name()
    {
        var message = ViberEventMapper.Map(Callback("""{ "type": "text", "text": "Hello" }"""));

        Assert.NotNull(message);
        Assert.Equal(ChannelType.Viber, message.Channel);
        Assert.Equal("5741311803571721087", message.ExternalMessageId);
        Assert.Equal("01234567890A=", message.ExternalChatId);
        Assert.Equal("Taras", message.ChatTitle);
        Assert.Equal(new DateTime(2026, 11, 25, 9, 46, 40, DateTimeKind.Utc), message.SentAt);
    }

    [Fact]
    [Trait("Req", "CHN-053")]
    public void Picture_text_becomes_the_caption()
    {
        var message = ViberEventMapper.Map(Callback("""{ "type": "picture", "text": "label", "media": "https://dl-media.viber.com/1.jpg", "file_name": "1.jpg" }"""));

        Assert.NotNull(message);
        Assert.Equal("label", message.Text);
        Assert.Equal(new Attachment("picture", "https://dl-media.viber.com/1.jpg", null, "1.jpg"), Assert.Single(message.Attachments));
    }

    [Fact]
    [Trait("Req", "CHN-055")]
    public async Task Reply_carries_the_auth_token_and_sender_name()
    {
        var handler = new StubHttpHandler(_ => (HttpStatusCode.OK, """{ "status": 0, "status_message": "ok", "message_token": 5741311803571721088 }"""));

        var sent = await Adapter(handler).SendAsync(new OutboundMessage("01234567890A=", "Hi Taras"), TestContext.Current.CancellationToken);

        var (request, body) = Assert.Single(handler.Requests);
        Assert.Equal("viber-token", Assert.Single(request.Headers.GetValues("X-Viber-Auth-Token")));
        Assert.Equal("https://chatapi.viber.com/pa/send_message", request.RequestUri!.ToString());
        var json = JsonDocument.Parse(body).RootElement;
        Assert.Equal("Aroma Lane", json.GetProperty("sender").GetProperty("name").GetString());
        Assert.Equal("01234567890A=", json.GetProperty("receiver").GetString());
        Assert.Equal("5741311803571721088", sent.ExternalMessageId);
    }

    [Fact]
    [Trait("Req", "CHN-056")]
    public async Task Receiver_not_subscribed_is_a_permanent_failure_and_other_errors_are_retried()
    {
        var notSubscribed = Adapter(new StubHttpHandler(_ => (HttpStatusCode.OK, """{ "status": 6, "status_message": "notSubscribed" }""")));
        var badData = Adapter(new StubHttpHandler(_ => (HttpStatusCode.OK, """{ "status": 3, "status_message": "badData" }""")));
        var ct = TestContext.Current.CancellationToken;

        await Assert.ThrowsAsync<PermanentDeliveryException>(() => notSubscribed.SendAsync(new OutboundMessage("u", "hi"), ct));
        var retried = await Assert.ThrowsAsync<InvalidOperationException>(() => badData.SendAsync(new OutboundMessage("u", "hi"), ct));
        Assert.Contains("badData", retried.Message, StringComparison.Ordinal);
    }
}
