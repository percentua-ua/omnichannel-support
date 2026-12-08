using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SupportHub.Integrations.Telegram;
using Telegram.Bot;

namespace SupportHub.UnitTests;

public sealed class TelegramWebhookSecretTests
{
    private const string BotToken = "123456:INVENTED-TOKEN";

    private static string Sha256Hex(string botToken) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(botToken)));

    [Fact]
    [Trait("Req", "CHN-015")]
    public void The_secret_is_the_sha256_of_the_bot_token()
    {
        var secret = new TelegramOptions { BotToken = BotToken }.WebhookSecret;

        Assert.Equal(Sha256Hex(BotToken), secret);
        Assert.Matches("^[0-9a-f]{64}$", secret);
        Assert.NotEqual(secret, new TelegramOptions { BotToken = "654321:OTHER-TOKEN" }.WebhookSecret);
        Assert.DoesNotContain(BotToken, secret, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "CHN-015")]
    public void Without_a_bot_there_is_no_secret() =>
        Assert.Equal("", new TelegramOptions().WebhookSecret);

    [Fact]
    [Trait("Req", "CHN-015")]
    public async Task The_webhook_is_registered_with_the_derived_secret_token()
    {
        var handler = new StubHttpHandler(_ => (HttpStatusCode.OK, """{"ok":true,"result":true}"""));
        var services = TestTenants.Services(new Dictionary<string, string?>
        {
            ["Telegram:BotToken"] = BotToken,
            ["Telegram:WebhookUrl"] = $"https://support.example.test/webhooks/{TestTenants.Id}/telegram"
        });
        services.AddHttpClient(nameof(TelegramBotClient)).ConfigurePrimaryHttpMessageHandler(() => handler);
        await using var provider = services.BuildAndEnter();
        var registrar = ActivatorUtilities.CreateInstance<TelegramWebhookRegistrar>(provider);

        await registrar.StartAsync(TestContext.Current.CancellationToken);

        var (request, body) = Assert.Single(handler.Requests);
        Assert.EndsWith("/setWebhook", request.RequestUri!.AbsolutePath, StringComparison.OrdinalIgnoreCase);
        using var json = JsonDocument.Parse(body);
        Assert.Equal(Sha256Hex(BotToken), json.RootElement.GetProperty("secret_token").GetString());
    }
}
