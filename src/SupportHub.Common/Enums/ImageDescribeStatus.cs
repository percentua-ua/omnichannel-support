namespace SupportHub.Common.Enums;

/// <summary>Where an image attachment is in being described (IMG-001, IMG-015, IMG-016).</summary>
public enum ImageDescribeStatus
{
    Pending,
    Done,

    /// <summary>Not described on purpose: too large, not decodable, over the per-message limit, or no downloader.</summary>
    Skipped,

    /// <summary>Description failed after all retries.</summary>
    Failed
}
