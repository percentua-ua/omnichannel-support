namespace SupportHub.Infrastructure.Knowledge;

public sealed class VoyageOptions
{
    public const string SectionName = "Voyage";

    public string ApiKey { get; set; } = "";
    public string BaseUrl { get; set; } = "https://api.voyageai.com/v1/";
    public string EmbeddingModel { get; set; } = "voyage-3.5";

    /// <summary>Must match the vector index; changing it requires a new index and a full re-sync.</summary>
    public int Dimensions { get; set; } = 1024;

    /// <summary>Empty disables reranking (results then use rank fusion order).</summary>
    public string RerankModel { get; set; } = "rerank-2.5";

    /// <summary>Reranked results below this relevance are dropped.</summary>
    public double MinRelevance { get; set; } = 0.3;

    public int BatchSize { get; set; } = 64;

    public bool IsEnabled => !string.IsNullOrWhiteSpace(ApiKey);
}
