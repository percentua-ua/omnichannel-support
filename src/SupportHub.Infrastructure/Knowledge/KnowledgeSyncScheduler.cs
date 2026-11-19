using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SupportHub.Core.Knowledge;
using SupportHub.Infrastructure.Coordination;
using SupportHub.Infrastructure.Jobs;

namespace SupportHub.Infrastructure.Knowledge;

/// <summary>Enqueues an incremental knowledge sync every interval. The lease keeps multiple instances from double-scheduling.</summary>
internal sealed class KnowledgeSyncScheduler(
    KnowledgeSyncTrigger trigger,
    LeaseStore leases,
    IEnumerable<IKnowledgeSource> sources,
    IOptions<KnowledgeOptions> knowledgeOptions,
    IOptions<VoyageOptions> voyageOptions,
    ILogger<KnowledgeSyncScheduler> logger) : BackgroundService
{
    private const string LeaseName = "knowledge-sync-scheduler";
    private readonly string _owner = $"{Environment.MachineName}:{Environment.ProcessId}:{Guid.NewGuid():N}";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!sources.Any() || !voyageOptions.Value.IsEnabled)
        {
            logger.LogWarning("No knowledge source or no Voyage:ApiKey configured; scheduled knowledge sync is disabled");
            return;
        }

        var interval = knowledgeOptions.Value.SyncInterval;
        using var timer = new PeriodicTimer(interval);
        do
        {
            try
            {
                // Lease TTL slightly below the interval: whoever schedules this tick owns it until the next one.
                if (await leases.TryAcquireAsync(LeaseName, _owner, interval * 0.9, stoppingToken))
                {
                    await trigger.TriggerAsync(full: false, stoppingToken);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Failed to schedule knowledge sync");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}

public sealed class KnowledgeSyncTrigger(JobQueue jobs)
{
    /// <returns>False when a sync is already queued or running.</returns>
    public async Task<bool> TriggerAsync(bool full, CancellationToken cancellationToken)
    {
        if (await jobs.HasActiveAsync(JobTypes.KnowledgeSync, cancellationToken))
        {
            return false;
        }
        await jobs.EnqueueAsync(JobTypes.KnowledgeSync, new KnowledgeSyncPayload(full), session: null, cancellationToken, maxAttempts: 3);
        return true;
    }
}
