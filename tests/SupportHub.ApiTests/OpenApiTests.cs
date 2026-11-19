using System.Text.Json;

namespace SupportHub.ApiTests;

public sealed class OpenApiTests : IClassFixture<ApiFactory>
{
    private readonly HttpClient _client;

    public OpenApiTests(ApiFactory factory) => _client = factory.CreateClient();

    [Fact]
    [Trait("Req", "API-005")]
    public async Task Every_get_endpoint_documents_its_json_response()
    {
        using var document = JsonDocument.Parse(
            await _client.GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken));

        var untyped = document.RootElement.GetProperty("paths").EnumerateObject()
            .Where(path => path.Name.StartsWith("/api/", StringComparison.Ordinal)
                           && path.Value.TryGetProperty("get", out var get)
                           && !(get.GetProperty("responses").TryGetProperty("200", out var ok)
                                && ok.TryGetProperty("content", out var content)
                                && content.TryGetProperty("application/json", out _)))
            .Select(path => path.Name);

        Assert.Empty(untyped);
    }

    [Fact]
    [Trait("Req", "API-005")]
    public async Task Schemas_are_named_and_numbers_are_numbers()
    {
        var json = await _client.GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.DoesNotContain("AnonymousType", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"pattern\"", json, StringComparison.Ordinal);
    }
}
