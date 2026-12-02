using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SupportHub.Common.Tenancy;
using SupportHub.Core.Tenancy;
using SupportHub.DataLayer.Repositories;

namespace SupportHub.Core.Knowledge;

/// <summary>
/// Queues an incremental knowledge sync for every tenant when the API starts, so a fresh database is filled without
/// waiting for the daily run. The daily run itself comes from the <c>knowledge-sync-cron</c> container (ADR 0013).
/// </summary>
internal sealed class KnowledgeStartupSync(
    KnowledgeSyncTrigger trigger,
    ILockRepository locks,
    IEmbeddingClient embedder,
    TenantSettings tenants,
    ITenantContext tenantContext,
    ILogger<KnowledgeStartupSync> logger) : BackgroundService
{
    private const string LockName = "knowledge-sync-startup";

    // Instances started together queue one sync between them; the lock lives in the tenant's database.
    private static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(5);

    private readonly string _owner = $"{Environment.MachineName}:{Environment.ProcessId}:{Guid.NewGuid():N}";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        foreach (var tenant in tenants.All)
        {
            using (tenantContext.Enter(tenant))
            {
                if (!embedder.IsEnabled)
                {
                    logger.LogWarning("Tenant {TenantId} has no configured embeddings provider; its knowledge sync is disabled", tenant.Id);
                    continue;
                }

                try
                {
                    if (await locks.TryAcquireAsync(LockName, _owner, LockDuration, stoppingToken))
                    {
                        await trigger.TriggerAsync(full: false, stoppingToken);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Failed to queue the startup knowledge sync of tenant {TenantId}", tenant.Id);
                }
            }
        }
    }
}
