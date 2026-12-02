using MongoDB.Bson;
using MongoDB.Driver;
using SupportHub.DataLayer.Mongo;

namespace SupportHub.DataLayer.Repositories;

internal sealed class LockRepository(MongoContext context, TimeProvider clock) : ILockRepository
{
    public async Task<bool> TryAcquireAsync(string name, string owner, TimeSpan duration, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var filter = Builders<BsonDocument>.Filter.And(
            Builders<BsonDocument>.Filter.Eq("_id", name),
            Builders<BsonDocument>.Filter.Or(
                Builders<BsonDocument>.Filter.Lt("expiresAt", now),
                Builders<BsonDocument>.Filter.Eq("owner", owner)));
        var update = Builders<BsonDocument>.Update
            .Set("owner", owner)
            .Set("expiresAt", now.Add(duration));

        try
        {
            await context.Locks.UpdateOneAsync(filter, update, new UpdateOptions { IsUpsert = true }, cancellationToken);
            return true;
        }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }
    }

    public Task ReleaseAsync(string name, string owner, CancellationToken cancellationToken) =>
        context.Locks.DeleteOneAsync(
            Builders<BsonDocument>.Filter.And(
                Builders<BsonDocument>.Filter.Eq("_id", name),
                Builders<BsonDocument>.Filter.Eq("owner", owner)),
            cancellationToken);
}
