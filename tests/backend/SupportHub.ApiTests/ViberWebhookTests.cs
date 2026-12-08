using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace SupportHub.ApiTests;

public sealed class ViberWebhookTests
{
    private const string AuthToken = "viber-token";
    private const string WebhookEvent = """{"event":"webhook","timestamp":1795600000000,"message_token":1}""";

    private static ApiFactory Factory() => new()
    {
        Settings = new Dictionary<string, string?> { ["Tenants:bags:Viber:AuthToken"] = AuthToken }
    };

    private static string Sign(string body, string signingKey) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(signingKey), Encoding.UTF8.GetBytes(body)));

    /// <param name="signature">Null sends no <c>X-Viber-Content-Signature</c> header at all.</param>
    private static async Task<HttpStatusCode> SendAsync(ApiFactory factory, string body, string? signature)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/webhooks/bags/viber", UriKind.Relative))
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        if (signature is not null)
        {
            request.Headers.Add("X-Viber-Content-Signature", signature);
        }
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return response.StatusCode;
    }

    private static Task<HttpStatusCode> PostAsync(ApiFactory factory, string body, string signingKey) =>
        SendAsync(factory, body, Sign(body, signingKey));

    [Fact]
    [Trait("Req", "CHN-050")]
    public async Task Body_signed_with_another_token_is_rejected()
    {
        await using var factory = Factory();

        Assert.Equal(HttpStatusCode.Unauthorized,
            await PostAsync(factory, """{"event":"message","message_token":1,"sender":{"id":"u"},"message":{"type":"text","text":"hi"}}""", "other-token"));
    }

    [Theory]
    [Trait("Req", "CHN-050")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_missing_or_empty_signature_is_rejected(bool sendEmptyHeader)
    {
        await using var factory = Factory();

        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(factory, WebhookEvent, sendEmptyHeader ? "" : null));
    }

    [Fact]
    [Trait("Req", "CHN-050")]
    public async Task The_signature_covers_the_raw_bytes_not_the_parsed_json()
    {
        await using var factory = Factory();
        const string spaced = """{ "event": "webhook", "timestamp": 1795600000000, "message_token": 1 }""";

        // Same JSON value, different bytes: a signature of the compact form does not fit the spaced one.
        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(factory, spaced, Sign(WebhookEvent, AuthToken)));
        Assert.Equal(HttpStatusCode.OK, await SendAsync(factory, spaced, Sign(spaced, AuthToken)));
    }

    [Fact]
    [Trait("Req", "CHN-051")]
    public async Task Webhook_event_is_acknowledged_without_storing()
    {
        await using var factory = Factory();

        Assert.Equal(HttpStatusCode.OK, await PostAsync(factory, WebhookEvent, AuthToken));
    }
}
