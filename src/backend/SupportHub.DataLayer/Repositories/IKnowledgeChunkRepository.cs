using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Transactions;

namespace SupportHub.DataLayer.Repositories;

/// <summary>Version and embedding model a source document was indexed with (taken from its first chunk).</summary>
public sealed record IndexedDocument(string SourceId, string Version, string EmbeddingModel);

public interface IKnowledgeChunkRepository
{
    /// <summary>Ids of the chunks nearest to <paramref name="vector"/>, best first.</summary>
    /// <exception cref="SearchUnavailableException">Vector search is not available.</exception>
    Task<IReadOnlyList<string>> VectorSearchIdsAsync(float[] vector, int limit, int numCandidates, CancellationToken cancellationToken);

    /// <summary>Ids of the chunks whose title or text best match <paramref name="query"/>, best first.</summary>
    /// <exception cref="SearchUnavailableException">Full-text search is not available.</exception>
    Task<IReadOnlyList<string>> TextSearchIdsAsync(string query, int limit, CancellationToken cancellationToken);

    /// <summary>The chunks with these ids, without their embeddings.</summary>
    Task<List<KnowledgeChunk>> GetManyAsync(IEnumerable<string> ids, CancellationToken cancellationToken);

    Task<IReadOnlyList<IndexedDocument>> ListIndexedDocumentsAsync(string source, CancellationToken cancellationToken);

    /// <summary>Inserts or replaces the chunks by id.</summary>
    Task UpsertAsync(IReadOnlyList<KnowledgeChunk> chunks, IDbSession? session, CancellationToken cancellationToken);

    /// <summary>Removes the chunks of a document from <paramref name="fromChunkIndex"/> on (left over after it got shorter).</summary>
    Task DeleteFromIndexAsync(string source, string sourceId, int fromChunkIndex, IDbSession? session, CancellationToken cancellationToken);

    /// <summary>Removes every chunk of these documents.</summary>
    Task DeleteDocumentsAsync(string source, IReadOnlyCollection<string> sourceIds, CancellationToken cancellationToken);

    Task<long> EstimatedCountAsync(CancellationToken cancellationToken);
}
