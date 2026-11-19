using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SupportHub.Infrastructure.Coordination;
using Telegram.Bot;
using Telegram.Bot.Types.Enums;

namespace SupportHub.Infrastructure.Channels.Telegram;

/// <summary>
/// Long polling for local development. Only one poller may run per bot (Telegram answers 409 otherwise),
/// so the loop runs only while this instance holds the lease.
/// </summary>
internal sealed class TelegramPollingService(
    ITelegramBotClient bot,
    TelegramUpdateProcessor processor,
    LeaseStore leases,
    IOptions<TelegramOptions> options,
    ILogger<TelegramPollingService> logger) : BackgroundService
{
    private const string LeaseName = "telegram-poller";
    private const int PollTimeoutSeconds = 25;
    private static readonly TimeSpan LeaseTtl = TimeSpan.FromSeconds(PollTimeoutSeconds + 35);
    private static readonly UpdateType[] AllowedUpdates = [UpdateType.Message];

    private readonly string _owner = $"{Environment.MachineName}:{Environment.ProcessId}:{Guid.NewGuid():N}";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (options.Value.Mode != TelegramMode.Polling)
        {
            return;
        }

        var webhookRemoved = false;
        int? offset = null;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await leases.TryAcquireAsync(LeaseName, _owner, LeaseTtl, stoppingToken))
                {
                    await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
                    continue;
                }

                if (!webhookRemoved)
                {
                    // getUpdates does not work while a webhook is set.
                    await bot.DeleteWebhook(cancellationToken: stoppingToken);
                    webhookRemoved = true;
                    logger.LogInformation("Telegram long polling started");
                }

                var updates = await bot.GetUpdates(offset, timeout: PollTimeoutSeconds, allowedUpdates: AllowedUpdates, cancellationToken: stoppingToken);
                foreach (var update in updates)
                {
                    await processor.ProcessAsync(update, stoppingToken);
                    offset = update.Id + 1;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // The offset only advances past stored updates, so the failed update is fetched again.
                logger.LogError(ex, "Telegram polling failed; retrying");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }

        await leases.ReleaseAsync(LeaseName, _owner, CancellationToken.None);
    }
}
