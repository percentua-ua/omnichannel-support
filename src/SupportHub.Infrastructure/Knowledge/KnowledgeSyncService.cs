using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using SupportHub.Core.Domain;
using SupportHub.Core.Knowledge;
using SupportHub.Infrastructure.Mongo;

namespace SupportHub.Infrastructure.Knowledge;

public sealed record KnowledgeSyncPayload(bool Full);

/// <summary>
/// Mirrors each knowledge source into <c>knowledge_chunks</c>: re-embeds changed documents
/// (new version or different embedding model) and removes chunks of documents no longer listed.
/// </summary>
public sealed class KnowledgeSyncService(
    MongoContext context,
    IEnumerable<IKnowledgeSource> sources,
    IEmbeddingClient embedder,
    IOptions<EmbeddingsOptions> embeddingsOptions,
    TimeProvider clock,
    ILogger<KnowledgeSyncService> logger)
{
    private readonly TextChunker _chunker = new();

    public async Task SyncAllAsync(bool full, CancellationToken cancellationToken)
    {
        if (!embedder.IsEnabled)
        {
            throw new InvalidOperationException(
                $"The {embeddingsOptions.Value.Provider} embeddings provider is not configured (Voyage needs Voyage:ApiKey)");
        }

        foreach (var source in sources)
        {
            await SyncSourceAsync(source, full, cancellationToken);
        }
    }

    private async Task SyncSourceAsync(IKnowledgeSource source, bool full, CancellationToken ct)
    {
        var state = new SyncState { Id = source.Name, LastRunAt = clock.GetUtcNow().UtcDateTime };
        try
        {
            var indexed = await LoadIndexedVersionsAsync(source.Name, ct);
            var model = embedder.Model;
            var seen = new HashSet<string>();

            await foreach (var document in source.ListAsync(ct))
            {
                seen.Add(document.Id);
                state.DocumentsSeen++;

                var isCurrent = indexed.TryGetValue(document.Id, out var existing)
                                && existing.Version == document.Version
                                && existing.Model == model;
                if (isCurrent && !full)
                {
                    continue;
                }

                state.ChunksWritten += await IndexDocumentAsync(source, document, ct);
                state.DocumentsChanged++;
            }

            var deleted = indexed.Keys.Where(id => !seen.Contains(id)).ToList();
            if (deleted.Count > 0)
            {
                await context.KnowledgeChunks.DeleteManyAsync(
                    x => x.Source == source.Name && deleted.Contains(x.SourceId), ct);
            }
            state.DocumentsDeleted = deleted.Count;
            state.LastSuccessAt = clock.GetUtcNow().UtcDateTime;

            logger.LogInformation(
                "Knowledge sync {Source}: {Seen} documents, {Changed} re-indexed ({Chunks} chunks), {Deleted} deleted",
                source.Name, state.DocumentsSeen, state.DocumentsChanged, state.ChunksWritten, state.DocumentsDeleted);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            state.LastError = ex.Message;
            throw;
        }
        finally
        {
            await SaveStateAsync(state);
        }
    }

    private async Task<int> IndexDocumentAsync(IKnowledgeSource source, SourceDocumentRef document, CancellationToken ct)
    {
        var sections = await source.LoadSectionsAsync(document, ct);
        var chunks = _chunker.Chunk(sections);
        var embeddings = chunks.Count == 0
            ? []
            : await embedder.EmbedAsync(chunks.Select(c => EmbeddingInput(document.Title, c)).ToList(), EmbeddingInputType.Document, ct);

        var now = clock.GetUtcNow().UtcDateTime;
        var writes = chunks.Select((chunk, index) =>
        {
            var entity = new KnowledgeChunk
            {
                Id = KnowledgeChunk.BuildId(source.Name, document.Id, index),
                Source = source.Name,
                SourceId = document.Id,
                SourceVersion = document.Version,
                ChunkIndex = index,
                SpaceKey = document.Scope,
                Title = document.Title,
                HeadingPath = [.. chunk.HeadingPath],
                Url = document.Url,
                Text = chunk.Text,
                Embedding = embeddings[index],
                EmbeddingModel = embedder.Model,
                UpdatedAt = now
            };
            return new ReplaceOneModel<KnowledgeChunk>(Builders<KnowledgeChunk>.Filter.Eq(x => x.Id, entity.Id), entity) { IsUpsert = true };
        }).ToList();

        // Upsert by deterministic id first, then trim leftovers, so the document is never missing from search.
        if (writes.Count > 0)
        {
            await context.KnowledgeChunks.BulkWriteAsync(writes, cancellationToken: ct);
        }
        await context.KnowledgeChunks.DeleteManyAsync(
            x => x.Source == source.Name && x.SourceId == document.Id && x.ChunkIndex >= chunks.Count, ct);

        return chunks.Count;
    }

    private static string EmbeddingInput(string title, TextChunk chunk)
    {
        var path = chunk.HeadingPath.Count > 0 ? $" > {string.Join(" > ", chunk.HeadingPath)}" : "";
        return $"{title}{path}\n\n{chunk.Text}";
    }

    private async Task<Dictionary<string, (string Version, string Model)>> LoadIndexedVersionsAsync(string source, CancellationToken ct)
    {
        var rows = await context.KnowledgeChunks
            .Find(x => x.Source == source && x.ChunkIndex == 0)
            .Project(x => new { x.SourceId, x.SourceVersion, x.EmbeddingModel })
            .ToListAsync(ct);
        return rows.ToDictionary(r => r.SourceId, r => (r.SourceVersion, r.EmbeddingModel));
    }

    private Task SaveStateAsync(SyncState state) =>
        context.SyncStates.ReplaceOneAsync(x => x.Id == state.Id, state, new ReplaceOptions { IsUpsert = true });
}
