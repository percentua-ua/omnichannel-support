using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SupportHub.Api.Controllers;

namespace SupportHub.ApiTests;

[Trait("Req", "CHN-016")]
public sealed class TelegramWebhookTests
{
    private const string BotToken = "123456:TEST-TOKEN";
    private static readonly string Secret = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(BotToken)));
    private static readonly Uri Webhook = new("/webhooks/bags/telegram", UriKind.Relative);

    private static ApiFactory Factory(bool configured = true) => new()
    {
        Settings = new Dictionary<string, string?>
        {
            ["Tenants:bags:Telegram:BotToken"] = configured ? BotToken : ""
        }
    };

    private static async Task<HttpStatusCode> PostAsync(WebApplicationFactory<Program> factory, string body, string? secret)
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
    [InlineData("")]
    [InlineData("wrong-secret")]
    [InlineData(BotToken)]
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

    [Fact]
    [Trait("Req", "CHN-016")]
    public async Task A_rejected_update_logs_a_warning_without_the_payload_or_the_secret()
    {
        var log = new RecordingLogger<WebhooksController>();
        await using var configured = Factory();
        await using var factory = configured.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<ILogger<WebhooksController>>(log)));

        Assert.Equal(HttpStatusCode.Unauthorized, await PostAsync(factory, """{"message":{"text":"Invented customer text"}}""", "guessed-secret"));

        var warning = Assert.Single(log.Warnings);
        Assert.Contains("bags", warning, StringComparison.Ordinal);
        Assert.Contains("X-Telegram-Bot-Api-Secret-Token", warning, StringComparison.Ordinal);
        Assert.DoesNotContain("Invented customer text", warning, StringComparison.Ordinal);
        Assert.DoesNotContain("guessed-secret", warning, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "CHN-015")]
    public async Task Only_the_sha256_of_the_bot_token_passes_the_secret_check()
    {
        await using var factory = Factory();

        // Past the secret check, the unparseable body is the next thing rejected.
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(factory, "not json", Secret));
    }

    [Fact]
    [Trait("Req", "CHN-015")]
    public async Task A_webhook_secret_left_in_the_configuration_is_ignored()
    {
        await using var factory = new ApiFactory
        {
            Settings = new Dictionary<string, string?>
            {
                ["Tenants:bags:Telegram:BotToken"] = BotToken,
                ["Tenants:bags:Telegram:WebhookSecret"] = "old-configured-secret"
            }
        };

        Assert.Equal(HttpStatusCode.Unauthorized, await PostAsync(factory, "not json", "old-configured-secret"));
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(factory, "not json", Secret));
    }
}
