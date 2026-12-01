using SupportHub.Core.Jobs;
using SupportHub.DataLayer.Entities;

namespace SupportHub.Core.Knowledge;

internal sealed class KnowledgeSyncJobHandler(KnowledgeSyncService sync) : IJobHandler
{
    public string JobType => JobTypes.KnowledgeSync;

    public TimeSpan Timeout => TimeSpan.FromMinutes(30);

    public Task HandleAsync(Job job, CancellationToken cancellationToken) =>
        sync.SyncAllAsync(JobQueue.ReadPayload<KnowledgeSyncPayload>(job).Full, cancellationToken);
}
