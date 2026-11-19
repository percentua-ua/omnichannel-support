using MongoDB.Bson;
using MongoDB.Driver;
using SupportHub.Infrastructure.Mongo;

namespace SupportHub.Infrastructure.Coordination;

/// <summary>Named leases for singleton work across instances (e.g. the Telegram poller).</summary>
public sealed class LeaseStore(MongoContext context, TimeProvider clock)
{
    /// <summary>Acquires or renews the lease. Returns false while another owner holds an unexpired lease.</summary>
    public async Task<bool> TryAcquireAsync(string name, string owner, TimeSpan ttl, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var filter = Builders<BsonDocument>.Filter.And(
            Builders<BsonDocument>.Filter.Eq("_id", name),
            Builders<BsonDocument>.Filter.Or(
                Builders<BsonDocument>.Filter.Lt("expiresAt", now),
                Builders<BsonDocument>.Filter.Eq("owner", owner)));
        var update = Builders<BsonDocument>.Update
            .Set("owner", owner)
            .Set("expiresAt", now.Add(ttl));

        try
        {
            await context.Leases.UpdateOneAsync(filter, update, new UpdateOptions { IsUpsert = true }, cancellationToken);
            return true;
        }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }
    }

    public Task ReleaseAsync(string name, string owner, CancellationToken cancellationToken) =>
        context.Leases.DeleteOneAsync(
            Builders<BsonDocument>.Filter.And(
                Builders<BsonDocument>.Filter.Eq("_id", name),
                Builders<BsonDocument>.Filter.Eq("owner", owner)),
            cancellationToken);
}
