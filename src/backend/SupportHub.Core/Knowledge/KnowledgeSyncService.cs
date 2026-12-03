using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SupportHub.Common.Enums;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Repositories;
using SupportHub.DataLayer.Transactions;

namespace SupportHub.Core.Knowledge;

public sealed record KnowledgeSyncPayload(bool Full);

/// <summary>
/// Mirrors each knowledge source into <c>knowledge_chunks</c>: re-embeds changed documents
/// (new version or different embedding model) and removes chunks of documents no longer listed.
/// </summary>
public sealed class KnowledgeSyncService(
    IKnowledgeChunkRepository chunks,
    IUnitOfWork unitOfWork,
    ISyncStateRepository syncStates,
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

        foreach (var source in sources.Where(s => s.IsEnabled))
        {
            await SyncSourceAsync(source, full, cancellationToken);
        }
    }

    private async Task SyncSourceAsync(IKnowledgeSource source, bool full, CancellationToken ct)
    {
        var state = new SyncState { Id = source.Name, LastRunAt = clock.GetUtcNow().UtcDateTime };
        try
        {
            var indexed = (await chunks.ListIndexedDocumentsAsync(source.Name, ct)).ToDictionary(d => d.SourceId);
            var model = embedder.Model;
            var seen = new HashSet<string>();

            await foreach (var document in source.ListAsync(ct))
            {
                seen.Add(document.Id);
                state.DocumentsSeen++;

                var isCurrent = indexed.TryGetValue(document.Id, out var existing)
                                && existing.Version == document.Version
                                && existing.EmbeddingModel == model;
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
                await chunks.DeleteDocumentsAsync(source.Name, deleted, ct);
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
        var textChunks = _chunker.Chunk(sections);
        var embeddings = textChunks.Count == 0
            ? []
            : await embedder.EmbedAsync(textChunks.Select(c => EmbeddingInput(document.Title, c)).ToList(), EmbeddingInputType.Document, ct);

        var now = clock.GetUtcNow().UtcDateTime;
        var entities = textChunks.Select((chunk, index) => new KnowledgeChunk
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
        }).ToList();

        // Upsert by deterministic id, then trim leftovers, so the document is never missing from search. One transaction:
        // chunk 0 carries the version the next sync compares (KNW-010), so it must never get ahead of the other chunks.
        await unitOfWork.InTransactionAsync(async (session, txCt) =>
        {
            await chunks.UpsertAsync(entities, session, txCt);
            await chunks.DeleteFromIndexAsync(source.Name, document.Id, textChunks.Count, session, txCt);
            return true;
        }, ct);

        return textChunks.Count;
    }

    private static string EmbeddingInput(string title, TextChunk chunk)
    {
        var path = chunk.HeadingPath.Count > 0 ? $" > {string.Join(" > ", chunk.HeadingPath)}" : "";
        return $"{title}{path}\n\n{chunk.Text}";
    }

    // Not cancellable: an interrupted sync still records its state.
    private Task SaveStateAsync(SyncState state) => syncStates.SaveAsync(state, CancellationToken.None);
}
