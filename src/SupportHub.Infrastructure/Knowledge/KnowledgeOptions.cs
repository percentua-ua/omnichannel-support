namespace SupportHub.Infrastructure.Knowledge;

public sealed class KnowledgeOptions
{
    public const string SectionName = "Knowledge";

    /// <summary>How often configured knowledge sources are re-synced.</summary>
    public TimeSpan SyncInterval { get; set; } = TimeSpan.FromMinutes(15);
}
