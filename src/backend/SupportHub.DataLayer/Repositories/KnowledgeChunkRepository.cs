using MongoDB.Bson;
using MongoDB.Driver;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Mongo;
using SupportHub.DataLayer.Transactions;

namespace SupportHub.DataLayer.Repositories;

/// <summary><c>$vectorSearch</c> and <c>$search</c> need mongot (Atlas, atlas-local or Community 8.3+ with search).</summary>
internal sealed class KnowledgeChunkRepository(MongoContext context) : IKnowledgeChunkRepository
{
    public Task<IReadOnlyList<string>> VectorSearchIdsAsync(float[] vector, int limit, int numCandidates, CancellationToken cancellationToken) =>
        IdsAsync(
        [
            new BsonDocument("$vectorSearch", new BsonDocument
            {
                ["index"] = SearchIndexes.KnowledgeVector,
                ["path"] = "embedding",
                ["queryVector"] = new BsonArray(vector.Select(v => (double)v)),
                ["numCandidates"] = numCandidates,
                ["limit"] = limit
            }),
            new BsonDocument("$project", new BsonDocument("_id", 1))
        ], cancellationToken);

    public Task<IReadOnlyList<string>> TextSearchIdsAsync(string query, int limit, CancellationToken cancellationToken) =>
        IdsAsync(
        [
            new BsonDocument("$search", new BsonDocument
            {
                ["index"] = SearchIndexes.KnowledgeText,
                ["text"] = new BsonDocument
                {
                    ["query"] = query,
                    ["path"] = new BsonArray { "title", "text" }
                }
            }),
            new BsonDocument("$limit", limit),
            new BsonDocument("$project", new BsonDocument("_id", 1))
        ], cancellationToken);

    public Task<List<KnowledgeChunk>> GetManyAsync(IEnumerable<string> ids, CancellationToken cancellationToken) =>
        context.KnowledgeChunks
            .Find(Builders<KnowledgeChunk>.Filter.In(x => x.Id, ids))
            .Project<KnowledgeChunk>(Builders<KnowledgeChunk>.Projection.Exclude(x => x.Embedding))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<IndexedDocument>> ListIndexedDocumentsAsync(string source, CancellationToken cancellationToken)
    {
        var rows = await context.KnowledgeChunks
            .Find(x => x.Source == source && x.ChunkIndex == 0)
            .Project(x => new { x.SourceId, x.SourceVersion, x.EmbeddingModel })
            .ToListAsync(cancellationToken);
        return rows.Select(r => new IndexedDocument(r.SourceId, r.SourceVersion, r.EmbeddingModel)).ToList();
    }

    public Task UpsertAsync(IReadOnlyList<KnowledgeChunk> chunks, IDbSession? session, CancellationToken cancellationToken)
    {
        if (chunks.Count == 0)
        {
            return Task.CompletedTask;
        }

        var writes = chunks
            .Select(chunk => new ReplaceOneModel<KnowledgeChunk>(Builders<KnowledgeChunk>.Filter.Eq(x => x.Id, chunk.Id), chunk) { IsUpsert = true })
            .ToList();
        return session.Handle() is { } handle
            ? context.KnowledgeChunks.BulkWriteAsync(handle, writes, cancellationToken: cancellationToken)
            : context.KnowledgeChunks.BulkWriteAsync(writes, cancellationToken: cancellationToken);
    }

    public Task DeleteFromIndexAsync(string source, string sourceId, int fromChunkIndex, IDbSession? session, CancellationToken cancellationToken)
    {
        var filter = Builders<KnowledgeChunk>.Filter.Where(
            x => x.Source == source && x.SourceId == sourceId && x.ChunkIndex >= fromChunkIndex);
        return session.Handle() is { } handle
            ? context.KnowledgeChunks.DeleteManyAsync(handle, filter, cancellationToken: cancellationToken)
            : context.KnowledgeChunks.DeleteManyAsync(filter, cancellationToken);
    }

    public Task DeleteDocumentsAsync(string source, IReadOnlyCollection<string> sourceIds, CancellationToken cancellationToken) =>
        context.KnowledgeChunks.DeleteManyAsync(x => x.Source == source && sourceIds.Contains(x.SourceId), cancellationToken);

    public Task<long> EstimatedCountAsync(CancellationToken cancellationToken) =>
        context.KnowledgeChunks.EstimatedDocumentCountAsync(cancellationToken: cancellationToken);

    private async Task<IReadOnlyList<string>> IdsAsync(BsonDocument[] pipeline, CancellationToken cancellationToken)
    {
        try
        {
            var collection = context.Database.GetCollection<BsonDocument>(MongoContext.Collections.KnowledgeChunks);
            using var cursor = await collection.AggregateAsync(
                PipelineDefinition<BsonDocument, BsonDocument>.Create(pipeline), cancellationToken: cancellationToken);
            var results = await cursor.ToListAsync(cancellationToken);
            return results.Select(doc => doc["_id"].AsString).ToList();
        }
        catch (MongoCommandException ex)
        {
            throw new SearchUnavailableException(ex.Message, ex);
        }
    }
}
