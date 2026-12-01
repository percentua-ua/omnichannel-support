using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SupportHub.Common.Enums;
using SupportHub.Core;
using SupportHub.Core.Integrations;
using SupportHub.DataLayer;
using SupportHub.Integrations;
using SupportHub.Integrations.Instagram;
using SupportHub.Integrations.WhatsApp;

namespace SupportHub.UnitTests;

[Trait("Req", "CHN-028")]
public sealed class MetaGraphClientTests
{
    private static IChannelAdapter Adapter<TClient>(
        ChannelType channel, StubHttpHandler handler, string? instagramGraphHost = null) where TClient : class
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Instagram:GraphHost"] = instagramGraphHost,
            ["Mongo:ConnectionString"] = "mongodb://localhost:1",
            ["Meta:GraphApiVersion"] = "v24.0",
            ["WhatsApp:AccessToken"] = "wa-token",
            ["WhatsApp:PhoneNumberId"] = "106540352242922",
            ["WhatsApp:BusinessAccountId"] = "WABA",
            ["Instagram:AccessToken"] = "ig-token",
            ["Instagram:AccountId"] = "17841400000000000"
        }).Build();
        var services = new ServiceCollection().AddLogging().AddDataLayer(configuration).AddCore(configuration).AddIntegrations(configuration);
        services.AddHttpClient<TClient>().ConfigurePrimaryHttpMessageHandler(() => handler);
        return services.BuildServiceProvider().GetServices<IChannelAdapter>().Single(a => a.Channel == channel);
    }

    [Fact]
    public async Task WhatsApp_posts_to_the_facebook_graph_with_the_bearer_token()
    {
        var handler = new StubHttpHandler(_ => (HttpStatusCode.OK, """{ "messages": [{ "id": "wamid.OUT" }] }"""));

        var sent = await Adapter<WhatsAppClient>(ChannelType.WhatsApp, handler)
            .SendAsync(new OutboundMessage("380501112233", "hi"), TestContext.Current.CancellationToken);

        var (request, _) = Assert.Single(handler.Requests);
        Assert.Equal("https://graph.facebook.com/v24.0/106540352242922/messages", request.RequestUri!.ToString());
        Assert.Equal("Bearer wa-token", request.Headers.Authorization!.ToString());
        Assert.Equal("wamid.OUT", sent.ExternalMessageId);
    }

    [Fact]
    public async Task Instagram_posts_to_the_facebook_graph_by_default_with_the_bearer_token()
    {
        var handler = new StubHttpHandler(_ => (HttpStatusCode.OK, """{ "recipient_id": "1", "message_id": "mid.OUT" }"""));

        var sent = await Adapter<InstagramClient>(ChannelType.Instagram, handler)
            .SendAsync(new OutboundMessage("1234567890123456", "hi"), TestContext.Current.CancellationToken);

        var (request, _) = Assert.Single(handler.Requests);
        Assert.Equal("https://graph.facebook.com/v24.0/17841400000000000/messages", request.RequestUri!.ToString());
        Assert.Equal("Bearer ig-token", request.Headers.Authorization!.ToString());
        Assert.Equal("mid.OUT", sent.ExternalMessageId);
    }

    [Fact]
    public async Task Instagram_uses_the_configured_graph_host()
    {
        var handler = new StubHttpHandler(_ => (HttpStatusCode.OK, """{ "recipient_id": "1", "message_id": "mid.OUT" }"""));

        await Adapter<InstagramClient>(ChannelType.Instagram, handler, instagramGraphHost: "graph.instagram.com")
            .SendAsync(new OutboundMessage("1234567890123456", "hi"), TestContext.Current.CancellationToken);

        var (request, _) = Assert.Single(handler.Requests);
        Assert.Equal("https://graph.instagram.com/v24.0/17841400000000000/messages", request.RequestUri!.ToString());
    }
}
