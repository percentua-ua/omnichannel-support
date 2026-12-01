namespace SupportHub.DataLayer.Entities;

public sealed class KnowledgeChunk
{
    /// <summary>Deterministic id: <c>{source}:{sourceId}:{chunkIndex}</c>.</summary>
    public string Id { get; set; } = default!;

    public string Source { get; set; } = default!;
    public string SourceId { get; set; } = default!;
    public string SourceVersion { get; set; } = "";
    public int ChunkIndex { get; set; }
    public string SpaceKey { get; set; } = "";
    public string Title { get; set; } = "";
    public List<string> HeadingPath { get; set; } = [];
    public string Url { get; set; } = "";
    public string Text { get; set; } = "";
    public float[] Embedding { get; set; } = [];
    public string EmbeddingModel { get; set; } = "";
    public DateTime UpdatedAt { get; set; }

    public static string BuildId(string source, string sourceId, int chunkIndex) => $"{source}:{sourceId}:{chunkIndex}";
}
