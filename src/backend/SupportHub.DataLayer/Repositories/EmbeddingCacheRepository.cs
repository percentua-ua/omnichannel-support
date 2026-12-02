using MongoDB.Bson;
using MongoDB.Driver;
using SupportHub.DataLayer.Mongo;

namespace SupportHub.DataLayer.Repositories;

internal sealed class EmbeddingCacheRepository(MongoContext context) : IEmbeddingCacheRepository
{
    public async Task<float[]?> GetAsync(string key, CancellationToken cancellationToken)
    {
        var cached = await context.EmbeddingCache.Find(Builders<BsonDocument>.Filter.Eq("_id", key)).FirstOrDefaultAsync(cancellationToken);
        return cached?["vector"].AsBsonArray.Select(v => (float)v.ToDouble()).ToArray();
    }

    public Task SetAsync(string key, float[] vector, DateTime createdAt, CancellationToken cancellationToken) =>
        context.EmbeddingCache.ReplaceOneAsync(
            Builders<BsonDocument>.Filter.Eq("_id", key),
            new BsonDocument
            {
                ["_id"] = key,
                ["vector"] = new BsonArray(vector.Select(v => (double)v)),
                ["createdAt"] = createdAt
            },
            new ReplaceOptions { IsUpsert = true },
            cancellationToken);
}
