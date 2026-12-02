using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SupportHub.Common.Tenancy;
using SupportHub.Core.Tenancy;

namespace SupportHub.Integrations.Viber;

/// <summary>
/// Registers every tenant's webhook once the app accepts requests, because Viber calls the URL back during
/// <c>set_webhook</c>. Failures are retried with backoff per tenant and never stop the app. Tenants without Viber are skipped.
/// </summary>
internal sealed class ViberWebhookRegistrar(
    ViberClient client,
    IOptions<ViberOptions> options,
    TenantSettings tenants,
    ITenantContext tenantContext,
    IHostApplicationLifetime lifetime,
    ILogger<ViberWebhookRegistrar> logger) : BackgroundService
{
    private static readonly TimeSpan MaxDelay = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using (lifetime.ApplicationStarted.Register(() => started.TrySetResult()))
        {
            await started.Task.WaitAsync(stoppingToken);
        }

        // In parallel: one tenant's retries don't hold up another's registration.
        await Task.WhenAll(tenants.All.Select(tenant => RegisterAsync(tenant, stoppingToken)));
    }

    private async Task RegisterAsync(TenantInfo tenant, CancellationToken stoppingToken)
    {
        using var entered = tenantContext.Enter(tenant);
        var settings = options.Value;
        if (!settings.IsEnabled)
        {
            return;
        }

        var url = settings.WebhookUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            logger.LogWarning("Viber:WebhookUrl of tenant {TenantId} is not set; Viber messages will not arrive", tenant.Id);
            return;
        }

        if (!TenantWebhookUrl.IsFor(url, tenant.Id, "viber"))
        {
            logger.LogError("Viber:WebhookUrl of tenant {TenantId} must end with {Path}; no webhook registered",
                tenant.Id, TenantWebhookUrl.PathFor(tenant.Id, "viber"));
            return;
        }

        var delay = TimeSpan.FromSeconds(5);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await client.SetWebhookAsync(url, stoppingToken);
                logger.LogInformation("Viber webhook of tenant {TenantId} registered at {Url}", tenant.Id, url);
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Registering the Viber webhook of tenant {TenantId} failed; retrying in {Delay}", tenant.Id, delay);
                await Task.Delay(delay, stoppingToken);
                delay = TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 2, MaxDelay.TotalSeconds));
            }
        }
    }
}
