using MongoDB.Driver;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Mongo;

namespace SupportHub.DataLayer.Repositories;

internal sealed class SyncStateRepository(MongoContext context) : ISyncStateRepository
{
    public Task<List<SyncState>> ListAsync(CancellationToken cancellationToken) =>
        context.SyncStates.Find(_ => true).ToListAsync(cancellationToken);

    public Task SaveAsync(SyncState state, CancellationToken cancellationToken) =>
        context.SyncStates.ReplaceOneAsync(x => x.Id == state.Id, state, new ReplaceOptions { IsUpsert = true }, cancellationToken);
}
