using SupportHub.DataLayer.Entities;

namespace SupportHub.DataLayer.Repositories;

public interface ISyncStateRepository
{
    Task<List<SyncState>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Inserts or replaces the state by <see cref="SyncState.Id"/>.</summary>
    Task SaveAsync(SyncState state, CancellationToken cancellationToken);
}
