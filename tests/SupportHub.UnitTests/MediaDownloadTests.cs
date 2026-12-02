using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SupportHub.Common.Enums;
using SupportHub.Core;
using SupportHub.Core.Integrations;
using SupportHub.DataLayer;
using SupportHub.DataLayer.Entities;
using SupportHub.Integrations;
using SupportHub.Integrations.Media;

namespace SupportHub.UnitTests;

public sealed class MediaDownloadTests
{
    [Fact]
    [Trait("Req", "IMG-010")]
    public async Task Instagram_media_download_sends_a_user_agent()
    {
        // Meta's CDN (lookaside.fbsbx.com) answers a request without User-Agent with an HTML page, not the image.
        var handler = new StubHttpHandler(_ => (HttpStatusCode.OK, "{}"));
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Mongo:ConnectionString"] = "mongodb://localhost:1",
            ["Instagram:AccessToken"] = "ig-token",
            ["Instagram:AccountId"] = "17841400000000000"
        }).Build();
        var services = new ServiceCollection().AddLogging().AddDataLayer(configuration).AddCore(configuration).AddIntegrations(configuration);
        services.AddHttpClient(UrlMediaDownloader.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
        var downloader = services.BuildServiceProvider().GetServices<IMediaDownloader>().Single(d => d.Channel == ChannelType.Instagram);

        await downloader.DownloadAsync(
            new Attachment("image", "https://lookaside.fbsbx.com/ig_messaging_cdn/?asset_id=1", null, null),
            maxBytes: 1024, TestContext.Current.CancellationToken);

        var request = Assert.Single(handler.Requests).Request;
        Assert.NotEmpty(request.Headers.UserAgent);
    }
}
