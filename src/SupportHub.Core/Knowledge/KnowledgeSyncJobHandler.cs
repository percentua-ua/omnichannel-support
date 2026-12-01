using SupportHub.Core.Jobs;
using SupportHub.DataLayer.Entities;

namespace SupportHub.Core.Knowledge;

internal sealed class KnowledgeSyncJobHandler(KnowledgeSyncService sync) : JobHandler<KnowledgeSyncPayload>
{
    public override string JobType => JobTypes.KnowledgeSync;

    public override TimeSpan Timeout => TimeSpan.FromMinutes(30);

    protected override Task HandleAsync(KnowledgeSyncPayload payload, Job job, CancellationToken cancellationToken) =>
        sync.SyncAllAsync(payload.Full, cancellationToken);
}
