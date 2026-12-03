using System.Text;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using SupportHub.Common.Enums;
using SupportHub.Core.Knowledge;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Mongo;
using SupportHub.DataLayer.Repositories;
using SupportHub.DataLayer.Transactions;

namespace SupportHub.IntegrationTests;

[Collection(MongoCollection.Name)]
public sealed class KnowledgeSyncTests(MongoFixture mongo)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    [Trait("Req", "KNW-012")]
    public async Task Failed_reindex_keeps_the_old_chunks_and_the_next_sync_retries_the_document()
    {
        var failingTrim = new FailingTrimChunkRepository();
        await using var app = await mongo.CreateAppAsync(configureServices: services =>
        {
            services.AddSingleton<IEmbeddingClient, FakeEmbeddingClient>();
            services.AddSingleton<IKnowledgeChunkRepository>(sp =>
            {
                failingTrim.Inner = new KnowledgeChunkRepository(sp.GetRequiredService<MongoContext>());
                return failingTrim;
            });
        });
        var documents = app.Services.GetRequiredService<KnowledgeDocumentService>();
        var sync = app.Services.GetRequiredService<KnowledgeSyncService>();

        await documents.UploadAsync([File("shipping.md", "# Shipping\n\nWe ship in 2 days.")], Ct);
        await sync.SyncAllAsync(full: false, Ct);
        var before = await FirstChunkAsync(app);

        await documents.UploadAsync([File("shipping.md", "# Shipping\n\nWe ship in 1 day.")], Ct);
        failingTrim.Fail = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => sync.SyncAllAsync(full: false, Ct));

        var afterFailure = await FirstChunkAsync(app);
        Assert.Equal(before.SourceVersion, afterFailure.SourceVersion);
        Assert.Contains("2 days", afterFailure.Text);

        failingTrim.Fail = false;
        await sync.SyncAllAsync(full: false, Ct);

        var afterRetry = await FirstChunkAsync(app);
        Assert.NotEqual(before.SourceVersion, afterRetry.SourceVersion);
        Assert.Contains("1 day", afterRetry.Text);
    }

    private static KnowledgeUpload File(string name, string content) => new(name, Encoding.UTF8.GetBytes(content));

    private static Task<KnowledgeChunk> FirstChunkAsync(TestApp app) =>
        app.Mongo.KnowledgeChunks.Find(c => c.Source == UploadedKnowledgeSource.SourceName && c.ChunkIndex == 0).SingleAsync(Ct);

    private sealed class FakeEmbeddingClient : IEmbeddingClient
    {
        public bool IsEnabled => true;
        public string Model => "fake-embeddings";
        public int Dimensions => 4;

        public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingInputType inputType, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<float[]>>(inputs.Select(_ => Enumerable.Repeat(0.5f, Dimensions).ToArray()).ToList());
    }

    /// <summary>The real repository, except that trimming leftover chunks can be made to fail after the upsert.</summary>
    private sealed class FailingTrimChunkRepository : IKnowledgeChunkRepository
    {
        public IKnowledgeChunkRepository Inner { get; set; } = null!;
        public bool Fail { get; set; }

        public Task<IReadOnlyList<string>> VectorSearchIdsAsync(float[] vector, int limit, int numCandidates, CancellationToken cancellationToken) =>
            Inner.VectorSearchIdsAsync(vector, limit, numCandidates, cancellationToken);

        public Task<IReadOnlyList<string>> TextSearchIdsAsync(string query, int limit, CancellationToken cancellationToken) =>
            Inner.TextSearchIdsAsync(query, limit, cancellationToken);

        public Task<List<KnowledgeChunk>> GetManyAsync(IEnumerable<string> ids, CancellationToken cancellationToken) =>
            Inner.GetManyAsync(ids, cancellationToken);

        public Task<IReadOnlyList<IndexedDocument>> ListIndexedDocumentsAsync(string source, CancellationToken cancellationToken) =>
            Inner.ListIndexedDocumentsAsync(source, cancellationToken);

        public Task UpsertAsync(IReadOnlyList<KnowledgeChunk> chunks, IDbSession? session, CancellationToken cancellationToken) =>
            Inner.UpsertAsync(chunks, session, cancellationToken);

        public Task DeleteFromIndexAsync(string source, string sourceId, int fromChunkIndex, IDbSession? session, CancellationToken cancellationToken) =>
            Fail
                ? throw new InvalidOperationException("Simulated failure after the upsert")
                : Inner.DeleteFromIndexAsync(source, sourceId, fromChunkIndex, session, cancellationToken);

        public Task DeleteDocumentsAsync(string source, IReadOnlyCollection<string> sourceIds, CancellationToken cancellationToken) =>
            Inner.DeleteDocumentsAsync(source, sourceIds, cancellationToken);

        public Task<long> EstimatedCountAsync(CancellationToken cancellationToken) => Inner.EstimatedCountAsync(cancellationToken);
    }
}
