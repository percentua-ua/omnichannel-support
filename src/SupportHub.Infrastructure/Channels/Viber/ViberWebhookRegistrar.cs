using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace SupportHub.Infrastructure.Channels.Viber;

/// <summary>
/// Registers the webhook once the app accepts requests, because Viber calls the URL back during <c>set_webhook</c>
/// (CHN-054). Failures are retried with backoff and never stop the app.
/// </summary>
internal sealed class ViberWebhookRegistrar(
    ViberClient client,
    IOptions<ViberOptions> options,
    IHostApplicationLifetime lifetime,
    ILogger<ViberWebhookRegistrar> logger) : BackgroundService
{
    private static readonly TimeSpan MaxDelay = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var url = options.Value.WebhookUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            logger.LogWarning("Viber:WebhookUrl is not set; Viber messages will not arrive");
            return;
        }

        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using (lifetime.ApplicationStarted.Register(() => started.TrySetResult()))
        {
            await started.Task.WaitAsync(stoppingToken);
        }

        var delay = TimeSpan.FromSeconds(5);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await client.SetWebhookAsync(url, stoppingToken);
                logger.LogInformation("Viber webhook registered at {Url}", url);
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Registering the Viber webhook failed; retrying in {Delay}", delay);
                await Task.Delay(delay, stoppingToken);
                delay = TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 2, MaxDelay.TotalSeconds));
            }
        }
    }
}
