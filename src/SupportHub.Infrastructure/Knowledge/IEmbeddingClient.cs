namespace SupportHub.Infrastructure.Knowledge;

public enum EmbeddingInputType
{
    Document,
    Query
}

public enum EmbeddingProvider
{
    Voyage,
    Ollama
}

public sealed class EmbeddingsOptions
{
    public const string SectionName = "Embeddings";

    public EmbeddingProvider Provider { get; set; } = EmbeddingProvider.Voyage;
}

/// <summary>The embeddings provider selected by <c>Embeddings:Provider</c> (KNW-017).</summary>
public interface IEmbeddingClient
{
    /// <summary>False when the provider is missing required configuration (e.g. an API key).</summary>
    bool IsEnabled { get; }

    /// <summary>Stored on each chunk; a different value re-indexes the document (KNW-010).</summary>
    string Model { get; }

    /// <summary>Vector size; must match the <c>knowledge_vector</c> index.</summary>
    int Dimensions { get; }

    Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingInputType inputType, CancellationToken cancellationToken);
}

internal static class EmbeddingVectors
{
    /// <summary>Throws when the model's output doesn't fit the configured index size (KNW-019).</summary>
    public static void EnsureDimensions(string provider, string model, int expected, IEnumerable<float[]> vectors)
    {
        foreach (var vector in vectors)
        {
            if (vector.Length != expected)
            {
                throw new InvalidOperationException(
                    $"{provider} model '{model}' returned {vector.Length}-dimensional vectors, but {provider}:Dimensions is {expected}. " +
                    $"Set {provider}:Dimensions to {vector.Length} (the vector index is updated at startup) or choose another model.");
            }
        }
    }
}
