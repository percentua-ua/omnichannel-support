using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using SupportHub.Common.Enums;
using SupportHub.Common.Extensions;

namespace SupportHub.Core.Knowledge;

/// <summary>Voyage AI embeddings (<c>POST /embeddings</c>) and reranking (<c>POST /rerank</c>).</summary>
public sealed class VoyageClient(HttpClient http, IOptions<VoyageOptions> options) : IEmbeddingClient
{
    public bool IsEnabled => options.Value.IsEnabled;
    public string Model => options.Value.EmbeddingModel;
    public int Dimensions => options.Value.Dimensions;

    /// <summary>Reranking needs a Voyage key and model, whichever provider embeds (KNW-031).</summary>
    public bool CanRerank => options.Value.IsEnabled && !string.IsNullOrWhiteSpace(options.Value.RerankModel);

    public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingInputType inputType, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var vectors = new List<float[]>(inputs.Count);

        foreach (var batch in inputs.Chunk(settings.BatchSize))
        {
            var request = new EmbeddingRequest(
                batch,
                settings.EmbeddingModel,
                inputType == EmbeddingInputType.Query ? "query" : "document",
                settings.Dimensions);
            var response = await PostAsync<EmbeddingRequest, EmbeddingResponse>("embeddings", request, cancellationToken);
            var embeddings = response.Data.OrderBy(d => d.Index).Select(d => d.Embedding).ToList();
            EmbeddingVectors.EnsureDimensions("Voyage", settings.EmbeddingModel, settings.Dimensions, embeddings);
            vectors.AddRange(embeddings);
        }

        return vectors;
    }

    public async Task<IReadOnlyList<(int Index, double Score)>> RerankAsync(
        string query, IReadOnlyList<string> documents, int topK, CancellationToken cancellationToken)
    {
        var request = new RerankRequest(query, documents, options.Value.RerankModel, topK);
        var response = await PostAsync<RerankRequest, RerankResponse>("rerank", request, cancellationToken);
        return response.Data.Select(d => (d.Index, d.RelevanceScore)).ToList();
    }

    private async Task<TResponse> PostAsync<TRequest, TResponse>(string path, TRequest request, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(settings.BaseUrl.WithTrailingSlash()), path))
        {
            Content = JsonContent.Create(request),
            Headers = { Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey) }
        };
        using var response = await http.SendAsync(message, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException(
                $"Voyage API returned {(int)response.StatusCode}: {(body.Length > 500 ? body[..500] : body)}", null, response.StatusCode);
        }

        return await response.Content.ReadFromJsonAsync<TResponse>(cancellationToken)
               ?? throw new InvalidOperationException($"Voyage API returned an empty {path} response");
    }

    private sealed record EmbeddingRequest(
        [property: JsonPropertyName("input")] IReadOnlyList<string> Input,
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("input_type")] string InputType,
        [property: JsonPropertyName("output_dimension")] int OutputDimension);

    private sealed record EmbeddingResponse([property: JsonPropertyName("data")] List<EmbeddingItem> Data);

    private sealed record EmbeddingItem(
        [property: JsonPropertyName("embedding")] float[] Embedding,
        [property: JsonPropertyName("index")] int Index);

    private sealed record RerankRequest(
        [property: JsonPropertyName("query")] string Query,
        [property: JsonPropertyName("documents")] IReadOnlyList<string> Documents,
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("top_k")] int TopK);

    private sealed record RerankResponse([property: JsonPropertyName("data")] List<RerankItem> Data);

    private sealed record RerankItem(
        [property: JsonPropertyName("index")] int Index,
        [property: JsonPropertyName("relevance_score")] double RelevanceScore);
}
