using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using SupportHub.Common.Enums;
using SupportHub.Core;
using SupportHub.Core.Knowledge;
using SupportHub.DataLayer;
using SupportHub.DataLayer.Mongo;
using SupportHub.Integrations;

namespace SupportHub.UnitTests;

public sealed class EmbeddingProviderTests
{
    private static IEmbeddingClient Embedder(Dictionary<string, string?> settings, StubHttpHandler? handler = null)
    {
        settings["Mongo:ConnectionString"] = "mongodb://localhost:1";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection().AddLogging().AddDataLayer(configuration).AddCore(configuration).AddIntegrations(configuration);
        if (handler is not null)
        {
            services.AddHttpClient<OllamaClient>().ConfigurePrimaryHttpMessageHandler(() => handler);
        }
        return services.BuildServiceProvider().GetRequiredService<IEmbeddingClient>();
    }

    /// <summary>Answers each /api/embed call with one vector per input: [batchStart + i, 0, 0, 0].</summary>
    private static StubHttpHandler FakeOllama(int dimensions = 4)
    {
        var next = 0;
        return new StubHttpHandler(request =>
        {
            var body = JsonDocument.Parse(request.Content!.ReadAsStringAsync().Result).RootElement;
            var vectors = body.GetProperty("input").EnumerateArray().Select(_ =>
            {
                var vector = new float[dimensions];
                vector[0] = next++;
                return vector;
            }).ToList();
            return (HttpStatusCode.OK, JsonSerializer.Serialize(new { model = "bge-m3", embeddings = vectors }));
        });
    }

    [Fact]
    [Trait("Req", "KNW-017")]
    public void Provider_setting_selects_the_embeddings_client()
    {
        var ollama = Embedder(new() { ["Embeddings:Provider"] = "Ollama" });
        var fallback = Embedder(new() { ["Voyage:ApiKey"] = "key" });

        Assert.IsType<OllamaClient>(ollama);
        Assert.Equal("bge-m3", ollama.Model);
        Assert.Equal(1024, ollama.Dimensions);
        Assert.True(ollama.IsEnabled);
        Assert.IsType<VoyageClient>(fallback);
        Assert.Equal("voyage-3.5", fallback.Model);
    }

    [Fact]
    [Trait("Req", "KNW-018")]
    public async Task Ollama_posts_batches_to_api_embed_and_keeps_input_order()
    {
        var handler = FakeOllama();
        var embedder = Embedder(new()
        {
            ["Embeddings:Provider"] = "Ollama",
            ["Ollama:Dimensions"] = "4",
            ["Ollama:BatchSize"] = "2"
        }, handler);

        var vectors = await embedder.EmbedAsync(["a", "b", "c"], EmbeddingInputType.Document, TestContext.Current.CancellationToken);

        Assert.Equal(2, handler.Requests.Count);
        Assert.All(handler.Requests, r =>
        {
            Assert.Equal("http://localhost:11434/api/embed", r.Request.RequestUri!.ToString());
            Assert.Null(r.Request.Headers.Authorization);
            Assert.Equal("bge-m3", JsonDocument.Parse(r.Body).RootElement.GetProperty("model").GetString());
        });
        Assert.Equal(["a", "b"], JsonDocument.Parse(handler.Requests[0].Body).RootElement.GetProperty("input").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal([0f, 1f, 2f], vectors.Select(v => v[0]));
    }

    [Fact]
    [Trait("Req", "KNW-019")]
    public async Task Wrong_vector_size_fails_with_model_and_both_sizes()
    {
        var embedder = Embedder(new()
        {
            ["Embeddings:Provider"] = "Ollama",
            ["Ollama:Dimensions"] = "4"
        }, FakeOllama(dimensions: 3));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            embedder.EmbedAsync(["a"], EmbeddingInputType.Query, TestContext.Current.CancellationToken));

        Assert.Contains("bge-m3", error.Message);
        Assert.Contains("returned 3-dimensional", error.Message);
        Assert.Contains("Ollama:Dimensions is 4", error.Message);
    }

    [Fact]
    [Trait("Req", "KNW-020")]
    public void Vector_index_needs_update_only_when_the_size_differs()
    {
        var listed = new BsonDocument
        {
            ["name"] = SearchIndexes.KnowledgeVector,
            ["latestDefinition"] = SearchIndexes.KnowledgeVectorDefinition(1024)
        };

        Assert.True(SearchIndexes.VectorIndexNeedsUpdate(listed, 768));
        Assert.False(SearchIndexes.VectorIndexNeedsUpdate(listed, 1024));
    }
}
