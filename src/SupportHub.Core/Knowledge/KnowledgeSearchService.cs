using Microsoft.Extensions.Options;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Repositories;

namespace SupportHub.Core.Knowledge;

public sealed record KnowledgeHit(KnowledgeChunk Chunk, double Score);

/// <summary>Hybrid retrieval: vector search + full-text search, merged with reciprocal rank fusion, then reranked.</summary>
public sealed class KnowledgeSearchService(
    IKnowledgeChunkRepository chunks,
    QueryEmbeddingCache embeddings,
    IEmbeddingClient embedder,
    VoyageClient voyage,
    IOptions<VoyageOptions> options)
{
    private const int CandidatesPerRetriever = 20;
    private const int VectorNumCandidates = 200;

    public async Task<IReadOnlyList<KnowledgeHit>> SearchAsync(string query, int topK, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (!embedder.IsEnabled || string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        var vector = await embeddings.EmbedQueryAsync(query, cancellationToken);
        var vectorTask = chunks.VectorSearchIdsAsync(vector, CandidatesPerRetriever, VectorNumCandidates, cancellationToken);
        var textTask = chunks.TextSearchIdsAsync(query, CandidatesPerRetriever, cancellationToken);
        await Task.WhenAll(vectorTask, textTask);

        var fused = RankFusion.Reciprocal([vectorTask.Result, textTask.Result])
            .Take(CandidatesPerRetriever)
            .ToList();
        if (fused.Count == 0)
        {
            return [];
        }

        var loaded = (await chunks.GetManyAsync(fused.Select(f => f.Id), cancellationToken)).ToDictionary(c => c.Id);
        var candidates = fused
            .Where(f => loaded.ContainsKey(f.Id))
            .Select(f => new KnowledgeHit(loaded[f.Id], f.Score))
            .ToList();

        if (!voyage.CanRerank)
        {
            return candidates.Take(topK).ToList();
        }

        var reranked = await voyage.RerankAsync(
            query,
            candidates.Select(c => $"{c.Chunk.Title}\n{c.Chunk.Text}").ToList(),
            topK,
            cancellationToken);
        return reranked
            .Where(r => r.Score >= settings.MinRelevance)
            .Select(r => candidates[r.Index] with { Score = r.Score })
            .ToList();
    }
}
