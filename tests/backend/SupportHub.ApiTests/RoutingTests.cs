using System.Net;

namespace SupportHub.ApiTests;

public sealed class RoutingTests : IClassFixture<ApiFactory>
{
    private readonly HttpClient _client;

    public RoutingTests(ApiFactory factory) => _client = factory.CreateClient();

    [Fact]
    [Trait("Req", "API-003")]
    public async Task Health_returns_ok()
    {
        var response = await _client.GetAsync(new Uri("/health", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [Trait("Req", "API-001")]
    [InlineData("/api/t/perfume/conversations/not-an-id")]
    [InlineData("/api/t/perfume/conversations/123")]
    [InlineData("/api/unknown")]
    [InlineData("/api/t/perfume/unknown")]
    public async Task Malformed_ids_and_unknown_api_routes_return_404(string path)
    {
        var response = await _client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    [Trait("Req", "API-006")]
    public async Task Api_routes_are_served_only_under_the_tenant_prefix()
    {
        var ct = TestContext.Current.CancellationToken;

        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync(new Uri("/api/t/perfume/system/status", UriKind.Relative), ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(new Uri("/api/system/status", UriKind.Relative), ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync(new Uri("/health", UriKind.Relative), ct)).StatusCode);
    }

    [Fact]
    [Trait("Req", "CHN-020")]
    public async Task Simulator_endpoint_is_absent_when_disabled()
    {
        using var content = new StringContent("""{ "customerName": "A", "text": "hi" }""", System.Text.Encoding.UTF8, "application/json");

        var response = await _client.PostAsync(new Uri("/api/t/perfume/simulator/messages", UriKind.Relative), content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
