namespace SupportHub.DataLayer.Entities;

public sealed class SyncState
{
    /// <summary><c>{source}:{scope}</c>, e.g. <c>confluence:SUP</c>.</summary>
    public string Id { get; set; } = default!;

    public DateTime? LastRunAt { get; set; }
    public DateTime? LastSuccessAt { get; set; }
    public int DocumentsSeen { get; set; }
    public int DocumentsChanged { get; set; }
    public int DocumentsDeleted { get; set; }
    public int ChunksWritten { get; set; }
    public string? LastError { get; set; }
}
