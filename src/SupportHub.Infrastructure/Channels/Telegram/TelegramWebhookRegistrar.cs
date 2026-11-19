using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Telegram.Bot;
using Telegram.Bot.Types.Enums;

namespace SupportHub.Infrastructure.Channels.Telegram;

internal sealed class TelegramWebhookRegistrar(
    ITelegramBotClient bot,
    IOptions<TelegramOptions> options,
    ILogger<TelegramWebhookRegistrar> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (settings.Mode != TelegramMode.Webhook)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(settings.WebhookUrl) || string.IsNullOrWhiteSpace(settings.WebhookSecret))
        {
            logger.LogError("Telegram webhook mode requires Telegram:WebhookUrl and Telegram:WebhookSecret");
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
