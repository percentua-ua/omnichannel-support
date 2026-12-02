using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace SupportHub.ApiTests;

public sealed class ViberWebhookTests
{
    private const string AuthToken = "viber-token";

    private static ApiFactory Factory() => new()
    {
        Settings = new Dictionary<string, string?> { ["Tenants:bags:Viber:AuthToken"] = AuthToken }
    };

    private static async Task<HttpStatusCode> PostAsync(ApiFactory factory, string body, string signingKey)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/webhooks/bags/viber", UriKind.Relative))
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-Viber-Content-Signature",
            Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(signingKey), Encoding.UTF8.GetBytes(body))));
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return response.StatusCode;
    }

    [Fact]
    [Trait("Req", "CHN-050")]
    public async Task Body_signed_with_another_token_is_rejected()
    {
        await using var factory = Factory();

        Assert.Equal(HttpStatusCode.Unauthorized,
            await PostAsync(factory, """{"event":"message","message_token":1,"sender":{"id":"u"},"message":{"type":"text","text":"hi"}}""", "other-token"));
    }

    [Fact]
    [Trait("Req", "CHN-051")]
    public async Task Webhook_event_is_acknowledged_without_storing()
    {
        await using var factory = Factory();

        Assert.Equal(HttpStatusCode.OK, await PostAsync(factory, """{"event":"webhook","timestamp":1795600000000,"message_token":1}""", AuthToken));
    }
}
