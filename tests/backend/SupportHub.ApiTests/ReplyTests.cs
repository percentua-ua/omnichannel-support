using System.Net;
using System.Net.Http.Json;

namespace SupportHub.ApiTests;

public sealed class ReplyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    [Trait("Req", "INB-011")]
    [Trait("Req", "API-002")]
    public async Task Empty_reply_is_rejected_with_problem_details()
    {
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync(
            new Uri("/api/t/perfume/conversations/6740a1b2c3d4e5f601234567/messages", UriKind.Relative),
            new { text = "   " },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }
}
