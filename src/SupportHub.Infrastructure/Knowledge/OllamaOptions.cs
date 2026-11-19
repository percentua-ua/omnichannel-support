namespace SupportHub.Infrastructure.Knowledge;

public sealed class OllamaOptions
{
    public const string SectionName = "Ollama";

    public string BaseUrl { get; set; } = "http://localhost:11434/";
    public string EmbeddingModel { get; set; } = "bge-m3";

    /// <summary>Must match the model's output and the vector index (bge-m3: 1024, nomic-embed-text: 768).</summary>
    public int Dimensions { get; set; } = 1024;

    public int BatchSize { get; set; } = 32;

    public bool IsEnabled => !string.IsNullOrWhiteSpace(BaseUrl) && !string.IsNullOrWhiteSpace(EmbeddingModel);
}
