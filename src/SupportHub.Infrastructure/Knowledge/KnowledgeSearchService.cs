using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;
using SupportHub.Core.Domain;
using SupportHub.Core.Knowledge;
using SupportHub.Infrastructure.Mongo;

namespace SupportHub.Infrastructure.Knowledge;

public sealed record KnowledgeHit(KnowledgeChunk Chunk, double Score);

/// <summary>Hybrid retrieval: $vectorSearch + $search, merged with reciprocal rank fusion, then reranked.</summary>
public sealed class KnowledgeSearchService(
    MongoContext context,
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
        var vectorTask = VectorSearchIdsAsync(vector, cancellationToken);
        var textTask = TextSearchIdsAsync(query, cancellationToken);
        await Task.WhenAll(vectorTask, textTask);

        var fused = RankFusion.Reciprocal([vectorTask.Result, textTask.Result])
            .Take(CandidatesPerRetriever)
            .ToList();
        if (fused.Count == 0)
        {
            return [];
        }

        var chunks = await LoadChunksAsync(fused.Select(f => f.Id), cancellationToken);
        var candidates = fused
            .Where(f => chunks.ContainsKey(f.Id))
            .Select(f => new KnowledgeHit(chunks[f.Id], f.Score))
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

    private async Task<IReadOnlyList<string>> VectorSearchIdsAsync(float[] vector, CancellationToken ct)
    {
        var pipeline = new[]
        {
            new BsonDocument("$vectorSearch", new BsonDocument
            {
                ["index"] = SearchIndexes.KnowledgeVector,
                ["path"] = "embedding",
                ["queryVector"] = new BsonArray(vector.Select(v => (double)v)),
                ["numCandidates"] = VectorNumCandidates,
                ["limit"] = CandidatesPerRetriever
            }),
            new BsonDocument("$project", new BsonDocument("_id", 1))
        };
        return await IdsAsync(pipeline, ct);
    }

    private async Task<IReadOnlyList<string>> TextSearchIdsAsync(string query, CancellationToken ct)
    {
        var pipeline = new[]
        {
            new BsonDocument("$search", new BsonDocument
            {
                ["index"] = SearchIndexes.KnowledgeText,
                ["text"] = new BsonDocument
                {
                    ["query"] = query,
                    ["path"] = new BsonArray { "title", "text" }
                }
            }),
            new BsonDocument("$limit", CandidatesPerRetriever),
            new BsonDocument("$project", new BsonDocument("_id", 1))
        };
        return await IdsAsync(pipeline, ct);
    }

    private async Task<IReadOnlyList<string>> IdsAsync(BsonDocument[] pipeline, CancellationToken ct)
    {
        var collection = context.Database.GetCollection<BsonDocument>(MongoContext.Collections.KnowledgeChunks);
        using var cursor = await collection.AggregateAsync(PipelineDefinition<BsonDocument, BsonDocument>.Create(pipeline), cancellationToken: ct);
        var results = await cursor.ToListAsync(ct);
        return results.Select(doc => doc["_id"].AsString).ToList();
    }

    private async Task<Dictionary<string, KnowledgeChunk>> LoadChunksAsync(IEnumerable<string> ids, CancellationToken ct)
    {
        var chunks = await context.KnowledgeChunks
            .Find(Builders<KnowledgeChunk>.Filter.In(x => x.Id, ids))
            .Project<KnowledgeChunk>(Builders<KnowledgeChunk>.Projection.Exclude(x => x.Embedding))
            .ToListAsync(ct);
        return chunks.ToDictionary(c => c.Id);
    }
}
