using System.Net;
using System.Text;

namespace SupportHub.ApiTests;

[Trait("Req", "CHN-016")]
public sealed class TelegramWebhookTests
{
    private const string Secret = "test-secret";
    private static readonly Uri Webhook = new("/webhooks/bags/telegram", UriKind.Relative);

    private static ApiFactory Factory(bool configured = true) => new()
    {
        Settings = new Dictionary<string, string?>
        {
            ["Tenants:bags:Telegram:BotToken"] = configured ? "123456:TEST-TOKEN" : "",
            ["Tenants:bags:Telegram:WebhookSecret"] = Secret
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
    public async Task Returns_404_when_telegram_is_not_configured()
    {
        await using var factory = Factory(configured: false);

        Assert.Equal(HttpStatusCode.NotFound, await PostAsync(factory, "{}", Secret));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong-secret")]
    public async Task Returns_401_for_missing_or_wrong_secret(string? secret)
    {
        await using var factory = Factory();

        Assert.Equal(HttpStatusCode.Unauthorized, await PostAsync(factory, "{}", secret));
    }

    [Fact]
    public async Task Returns_400_for_unparseable_body()
    {
        await using var factory = Factory();

        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(factory, "not json", Secret));
    }
}
