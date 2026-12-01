using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Telegram.Bot;
using Telegram.Bot.Types.Enums;

namespace SupportHub.Integrations.Telegram;

/// <summary>Points the bot at <see cref="TelegramOptions.WebhookUrl"/> on every start, so a new tunnel address only needs a restart.</summary>
internal sealed class TelegramWebhookRegistrar(
    ITelegramBotClient bot,
    IOptions<TelegramOptions> options,
    ILogger<TelegramWebhookRegistrar> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.WebhookUrl) || string.IsNullOrWhiteSpace(settings.WebhookSecret))
        {
            logger.LogError("Telegram needs Telegram:WebhookUrl and Telegram:WebhookSecret to receive messages; no webhook registered");
            return;
        }

        try
        {
            await bot.SetWebhook(
                settings.WebhookUrl,
                allowedUpdates: [UpdateType.Message],
                secretToken: settings.WebhookSecret,
                cancellationToken: cancellationToken);
            logger.LogInformation("Telegram webhook registered at {Url}", settings.WebhookUrl);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to register Telegram webhook at {Url}", settings.WebhookUrl);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
