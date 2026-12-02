using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using SupportHub.Common.Enums;
using SupportHub.Common.Extensions;

namespace SupportHub.Core.Knowledge;

/// <summary>Local embeddings through an Ollama server (<c>POST /api/embed</c>), KNW-018.</summary>
public sealed class OllamaClient(HttpClient http, IOptions<OllamaOptions> options) : IEmbeddingClient
{
    public bool IsEnabled => options.Value.IsEnabled;
    public string Model => options.Value.EmbeddingModel;
    public int Dimensions => options.Value.Dimensions;

    /// <remarks>Models like bge-m3 use the same encoding for queries and documents, so the input type is not sent.</remarks>
    public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingInputType inputType, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var vectors = new List<float[]>(inputs.Count);

        foreach (var batch in inputs.Chunk(Math.Max(1, settings.BatchSize)))
        {
            using var response = await http.PostAsJsonAsync(
                new Uri(new Uri(settings.BaseUrl.WithTrailingSlash()), "api/embed"), new EmbedRequest(settings.EmbeddingModel, batch, Truncate: true), cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                throw new HttpRequestException(
                    $"Ollama returned {(int)response.StatusCode}: {(body.Length > 500 ? body[..500] : body)}", null, response.StatusCode);
            }

            var result = await response.Content.ReadFromJsonAsync<EmbedResponse>(cancellationToken);
            if (result?.Embeddings is not { } embeddings || embeddings.Count != batch.Length)
            {
                throw new InvalidOperationException(
                    $"Ollama returned {result?.Embeddings?.Count ?? 0} embeddings for {batch.Length} inputs (model '{settings.EmbeddingModel}')");
            }

            EmbeddingVectors.EnsureDimensions("Ollama", settings.EmbeddingModel, settings.Dimensions, embeddings);
            vectors.AddRange(embeddings);
        }

        return vectors;
    }

    private sealed record EmbedRequest(
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("input")] IReadOnlyList<string> Input,
        [property: JsonPropertyName("truncate")] bool Truncate);

    private sealed record EmbedResponse([property: JsonPropertyName("embeddings")] List<float[]>? Embeddings);
}
