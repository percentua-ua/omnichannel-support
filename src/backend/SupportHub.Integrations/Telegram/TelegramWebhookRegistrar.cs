using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SupportHub.Common.Tenancy;
using SupportHub.Core.Tenancy;
using Telegram.Bot;
using Telegram.Bot.Types.Enums;

namespace SupportHub.Integrations.Telegram;

/// <summary>
/// Points every tenant's bot at its <see cref="TelegramOptions.WebhookUrl"/> on every start, so a new tunnel address
/// only needs a restart. Tenants without Telegram are skipped.
/// </summary>
internal sealed class TelegramWebhookRegistrar(
    Func<ITelegramBotClient> bot,
    IOptions<TelegramOptions> options,
    TenantSettings tenants,
    ITenantContext tenantContext,
    ILogger<TelegramWebhookRegistrar> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        foreach (var tenant in tenants.All)
        {
            using (tenantContext.Enter(tenant))
            {
                await RegisterAsync(tenant.Id, cancellationToken);
            }
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private async Task RegisterAsync(string tenantId, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (!settings.IsEnabled)
        {
            return;
        }
        if (string.IsNullOrWhiteSpace(settings.WebhookUrl))
        {
            logger.LogError("Telegram of tenant {TenantId} needs Telegram:WebhookUrl to receive messages; no webhook registered", tenantId);
            return;
        }

        if (!TenantWebhookUrl.IsFor(settings.WebhookUrl, tenantId, "telegram"))
        {
            logger.LogError("Telegram:WebhookUrl of tenant {TenantId} must end with {Path}; no webhook registered",
                tenantId, TenantWebhookUrl.PathFor(tenantId, "telegram"));
            return;
        }

        try
        {
            await bot().SetWebhook(
                settings.WebhookUrl,
                allowedUpdates: [UpdateType.Message],
                secretToken: settings.WebhookSecret,
                cancellationToken: cancellationToken);
            logger.LogInformation("Telegram webhook of tenant {TenantId} registered at {Url}", tenantId, settings.WebhookUrl);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to register the Telegram webhook of tenant {TenantId} at {Url}", tenantId, settings.WebhookUrl);
        }
    }
}
