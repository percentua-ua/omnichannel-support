namespace SupportHub.DataLayer.Repositories;

/// <summary>Query embeddings by key in <c>embedding_cache</c>; entries expire after 30 days (TTL index).</summary>
public interface IEmbeddingCacheRepository
{
    Task<float[]?> GetAsync(string key, CancellationToken cancellationToken);

    Task SetAsync(string key, float[] vector, DateTime createdAt, CancellationToken cancellationToken);
}
