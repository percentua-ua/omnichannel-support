using System.Net;
using Microsoft.Extensions.Options;
using SupportHub.Integrations.Confluence;

namespace SupportHub.UnitTests;

public sealed class ConfluenceKnowledgeSourceTests
{
    [Fact]
    [Trait("Req", "KNW-004")]
    public async Task Requests_and_next_links_stay_under_a_scoped_token_gateway_base_url()
    {
        const string gateway = "https://api.atlassian.com/ex/confluence/00000000-0000-0000-0000-000000000001/";
        using var handler = new StubHttpHandler(request => request.RequestUri!.AbsolutePath.EndsWith("/spaces", StringComparison.Ordinal)
            ? (HttpStatusCode.OK, """{"results":[{"id":"42"}]}""")
            : request.RequestUri.Query.Contains("cursor", StringComparison.Ordinal)
                ? (HttpStatusCode.OK, """{"results":[],"_links":{}}""")
                : (HttpStatusCode.OK, """{"results":[{"id":"7","title":"Returns","version":{"number":3},"_links":{"webui":"/spaces/BAGS/pages/7"}}],"_links":{"base":"https://invented.atlassian.net/wiki","next":"/wiki/api/v2/spaces/42/pages?cursor=abc"}}"""));
        using var http = new HttpClient(handler);
        var options = Options.Create(new ConfluenceOptions { BaseUrl = gateway, Email = "ops@example.com", ApiToken = "invented", SpaceKeys = ["BAGS"] });
        var source = new ConfluenceKnowledgeSource(http, options);

        var pages = await source.ListAsync(TestContext.Current.CancellationToken).ToListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(
            [
                gateway + "wiki/api/v2/spaces?keys=BAGS",
                gateway + "wiki/api/v2/spaces/42/pages?status=current&limit=250",
                gateway + "wiki/api/v2/spaces/42/pages?cursor=abc"
            ],
            handler.Requests.Select(r => r.Request.RequestUri!.AbsoluteUri));
        Assert.Equal("https://invented.atlassian.net/wiki/spaces/BAGS/pages/7", Assert.Single(pages).Url);
    }
}
