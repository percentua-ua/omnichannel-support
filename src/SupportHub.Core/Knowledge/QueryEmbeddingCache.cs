using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using SupportHub.Common.Enums;
using SupportHub.DataLayer.Repositories;

namespace SupportHub.Core.Knowledge;

/// <summary>Caches query embeddings in <c>embedding_cache</c> (TTL index) so repeated questions skip the embeddings call.</summary>
public sealed class QueryEmbeddingCache(IEmbeddingCacheRepository cache, IEmbeddingClient embedder, IOptions<EmbeddingsOptions> options, TimeProvider clock)
{
    public async Task<float[]> EmbedQueryAsync(string query, CancellationToken cancellationToken)
    {
        var key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{options.Value.Provider}|{embedder.Model}|{embedder.Dimensions}|{query}")));

        if (await cache.GetAsync(key, cancellationToken) is { } cached)
        {
            return cached;
        }

        var vector = (await embedder.EmbedAsync([query], EmbeddingInputType.Query, cancellationToken))[0];
        await cache.SetAsync(key, vector, clock.GetUtcNow().UtcDateTime, cancellationToken);
        return vector;
    }
}
