using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SupportHub.DataLayer.Repositories;

namespace SupportHub.Core.Knowledge;

/// <summary>
/// Queues an incremental knowledge sync when the API starts, so a fresh database is filled without waiting for the
/// daily run. The daily run itself comes from the <c>knowledge-sync-cron</c> container (ADR 0013).
/// </summary>
internal sealed class KnowledgeStartupSync(
    KnowledgeSyncTrigger trigger,
    ILockRepository locks,
    IEmbeddingClient embedder,
    ILogger<KnowledgeStartupSync> logger) : BackgroundService
{
    private const string LockName = "knowledge-sync-startup";

    // Instances started together queue one sync between them.
    private static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(5);

    private readonly string _owner = $"{Environment.MachineName}:{Environment.ProcessId}:{Guid.NewGuid():N}";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!embedder.IsEnabled)
        {
            logger.LogWarning("No configured embeddings provider; knowledge sync is disabled");
            return;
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
            logger.LogError(ex, "Failed to queue the startup knowledge sync");
        }
    }
}
