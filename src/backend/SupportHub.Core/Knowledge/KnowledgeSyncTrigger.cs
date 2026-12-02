using SupportHub.Core.Jobs;

namespace SupportHub.Core.Knowledge;

public sealed class KnowledgeSyncTrigger(JobQueue jobs)
{
    /// <summary>
    /// Queues a sync unless one is already waiting in the queue. A sync that is running may have listed the documents
    /// before a change, so a new one is queued behind it.
    /// </summary>
    /// <returns>False when a sync is already queued.</returns>
    public async Task<bool> TriggerAsync(bool full, CancellationToken cancellationToken)
    {
        if (await jobs.HasPendingAsync(JobTypes.KnowledgeSync, cancellationToken))
        {
            return false;
        }
        await jobs.EnqueueAsync(JobTypes.KnowledgeSync, new KnowledgeSyncPayload(full), session: null, cancellationToken, maxAttempts: 3);
        return true;
    }
}
