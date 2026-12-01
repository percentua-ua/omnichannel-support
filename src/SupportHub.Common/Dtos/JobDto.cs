using SupportHub.Common.Enums;

namespace SupportHub.Common.Dtos;

/// <param name="Payload">JSON payload; each job handler owns its shape.</param>
/// <param name="TraceParent">W3C <c>traceparent</c> of the operation that queued the job; every attempt continues that trace.</param>
public sealed record JobDto(
    string Id,
    string Type,
    string Payload,
    JobStatus Status,
    DateTime RunAt,
    int Attempts,
    int MaxAttempts,
    string? LockedBy,
    DateTime? LockedUntil,
    string? LastError,
    DateTime CreatedAt,
    DateTime? CompletedAt,
    string? TraceParent);
