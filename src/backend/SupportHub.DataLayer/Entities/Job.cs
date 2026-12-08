using SupportHub.Common.Enums;

namespace SupportHub.DataLayer.Entities;

public sealed class Job
{
    public string Id { get; set; } = default!;
    public string Type { get; set; } = default!;

    /// <summary>JSON payload; each job handler owns its shape.</summary>
    public string Payload { get; set; } = "{}";

    public JobStatus Status { get; set; }
    public DateTime RunAt { get; set; }
    public int Attempts { get; set; }
    public int MaxAttempts { get; set; }
    public string? LockedBy { get; set; }
    public DateTime? LockedUntil { get; set; }
    public string? LastError { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }

    public string? ConversationId { get; set; }

    /// <summary>W3C <c>traceparent</c> of the operation that queued the job; every attempt continues that trace.</summary>
    public string? TraceParent { get; set; }
}
