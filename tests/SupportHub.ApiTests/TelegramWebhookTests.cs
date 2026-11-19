using System.Net;
using System.Text;

namespace SupportHub.ApiTests;

[Trait("Req", "CHN-016")]
public sealed class TelegramWebhookTests
{
    private const string Secret = "test-secret";
    private static readonly Uri Webhook = new("/webhooks/telegram", UriKind.Relative);

    private static ApiFactory Factory(string mode) => new()
    {
        Settings = new Dictionary<string, string?>
        {
            ["Telegram:BotToken"] = "123456:TEST-TOKEN",
            ["Telegram:Mode"] = mode,
            ["Telegram:WebhookSecret"] = Secret
        }
    };

    private static async Task<HttpStatusCode> PostAsync(ApiFactory factory, string body, string? secret)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, Webhook)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        if (secret is not null)
        {
            request.Headers.Add("X-Telegram-Bot-Api-Secret-Token", secret);
        }
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return response.StatusCode;
    }

    [Fact]
    public async Task Returns_404_when_webhook_mode_is_off()
    {
        await using var factory = Factory("Polling");

        Assert.Equal(HttpStatusCode.NotFound, await PostAsync(factory, "{}", Secret));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong-secret")]
    public async Task Returns_401_for_missing_or_wrong_secret(string? secret)
    {
        await using var factory = Factory("Webhook");

        Assert.Equal(HttpStatusCode.Unauthorized, await PostAsync(factory, "{}", secret));
    }

    [Fact]
    public async Task Returns_400_for_unparseable_body()
    {
        await using var factory = Factory("Webhook");

        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(factory, "not json", Secret));
    }
}
