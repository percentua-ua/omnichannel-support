namespace SupportHub.Core.Images;

/// <summary>Image descriptions (specs/capabilities/images).</summary>
public sealed class ImageOptions
{
    public const string SectionName = "Images";

    /// <summary>On by default; also needs <c>Anthropic:ApiKey</c> (IMG-001).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Images described per message; the rest are skipped (IMG-003).</summary>
    public int MaxPerMessage { get; set; } = 3;

    /// <summary>Larger downloads are skipped (IMG-011).</summary>
    public long MaxDownloadBytes { get; set; } = 20 * 1024 * 1024;

    /// <summary>Long edge of the image sent to Claude and stored for operators (IMG-012).</summary>
    public int MaxLongEdge { get; set; } = 1568;

    /// <summary>How long a draft waits for pending descriptions (IMG-021).</summary>
    public TimeSpan DraftWait { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Keep the prepared image so operators can open it (IMG-040).</summary>
    public bool StoreForOperators { get; set; } = true;

    public int RetentionDays { get; set; } = 7;
}
