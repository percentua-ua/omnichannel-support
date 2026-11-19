using SupportHub.Core.Domain;
using SupportHub.Infrastructure.Jobs;

namespace SupportHub.Infrastructure.Knowledge;

internal sealed class KnowledgeSyncJobHandler(KnowledgeSyncService sync) : IJobHandler
{
    public string JobType => JobTypes.KnowledgeSync;

    public TimeSpan Timeout => TimeSpan.FromMinutes(30);

    public Task HandleAsync(Job job, CancellationToken cancellationToken) =>
        sync.SyncAllAsync(JobQueue.ReadPayload<KnowledgeSyncPayload>(job).Full, cancellationToken);
}
