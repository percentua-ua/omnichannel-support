using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;
using SupportHub.Infrastructure.Mongo;

namespace SupportHub.Infrastructure.Knowledge;

/// <summary>Caches query embeddings in <c>embedding_cache</c> (TTL index) so repeated questions skip the embeddings call.</summary>
public sealed class QueryEmbeddingCache(MongoContext context, IEmbeddingClient embedder, IOptions<EmbeddingsOptions> options, TimeProvider clock)
{
    public async Task<float[]> EmbedQueryAsync(string query, CancellationToken cancellationToken)
    {
        var key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{options.Value.Provider}|{embedder.Model}|{embedder.Dimensions}|{query}")));

        var cached = await context.EmbeddingCache.Find(Builders<BsonDocument>.Filter.Eq("_id", key)).FirstOrDefaultAsync(cancellationToken);
        if (cached is not null)
        {
            return cached["vector"].AsBsonArray.Select(v => (float)v.ToDouble()).ToArray();
        }

        var vector = (await embedder.EmbedAsync([query], EmbeddingInputType.Query, cancellationToken))[0];
        await context.EmbeddingCache.ReplaceOneAsync(
            Builders<BsonDocument>.Filter.Eq("_id", key),
            new BsonDocument
            {
                ["_id"] = key,
                ["vector"] = new BsonArray(vector.Select(v => (double)v)),
                ["createdAt"] = clock.GetUtcNow().UtcDateTime
            },
            new ReplaceOptions { IsUpsert = true },
            cancellationToken);
        return vector;
    }
}
