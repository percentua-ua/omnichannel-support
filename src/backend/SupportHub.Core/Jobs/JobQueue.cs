using System.Text.Json;
using SupportHub.Common.Enums;
using SupportHub.Common.Observability;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Repositories;
using SupportHub.DataLayer.Transactions;

namespace SupportHub.Core.Jobs;

public static class JobTypes
{
    public const string SendReply = "send_reply";
    public const string KnowledgeSync = "knowledge_sync";
    public const string DescribeImage = "describe_image";
}

/// <summary>Durable job queue on the <c>jobs</c> collection: atomic claim, retries with backoff, dead-lettering.</summary>
public sealed class JobQueue(IJobRepository jobs, TimeProvider clock)
{
    private static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromMinutes(10);

    /// <param name="session">Enqueue inside this transaction, so the job exists only if the rest of it commits.</param>
    /// <param name="conversationId">The conversation the job works on; its queued jobs go when it is deleted (INB-030).</param>
    public async Task<Job> EnqueueAsync<TPayload>(
        string type,
        TPayload payload,
        IDbSession? session,
        CancellationToken cancellationToken,
        int maxAttempts = 5,
        string? conversationId = null)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var job = new Job
        {
            Type = type,
            Payload = JsonSerializer.Serialize(payload, PayloadJson),
            Status = JobStatus.Pending,
            RunAt = now,
            MaxAttempts = maxAttempts,
            CreatedAt = now,
            TraceParent = Telemetry.CurrentTraceParent(),
            ConversationId = conversationId
        };

        await jobs.InsertAsync(job, session, cancellationToken);
        return job;
    }

    public static TPayload ReadPayload<TPayload>(Job job) =>
        JsonSerializer.Deserialize<TPayload>(job.Payload, PayloadJson)
        ?? throw new InvalidOperationException($"Job {job.Id} has an empty payload");

    /// <summary>Claims the next due job, including running jobs whose worker's lock expired (crashed worker).</summary>
    public Task<Job?> ClaimNextAsync(string workerId, TimeSpan lockDuration, CancellationToken cancellationToken) =>
        jobs.ClaimNextAsync(workerId, clock.GetUtcNow().UtcDateTime, lockDuration, cancellationToken);

    /// <summary>Sets the job's lock to expire <paramref name="lockDuration"/> from now.</summary>
    /// <returns>False when another worker owns the job now.</returns>
    public Task<bool> SetLockAsync(Job job, TimeSpan lockDuration, CancellationToken cancellationToken) =>
        jobs.SetLockAsync(job, clock.GetUtcNow().UtcDateTime.Add(lockDuration), cancellationToken);

    public Task CompleteAsync(Job job, CancellationToken cancellationToken) =>
        jobs.CompleteAsync(job, clock.GetUtcNow().UtcDateTime, cancellationToken);

    /// <param name="permanent">Retrying can't help: the job becomes dead right away (CHN-064).</param>
    /// <returns>True when the job ran out of attempts (or failed permanently) and is now dead.</returns>
    public async Task<bool> FailAsync(Job job, string error, CancellationToken cancellationToken, bool permanent = false)
    {
        var isDead = permanent || job.Attempts >= job.MaxAttempts;
        if (isDead)
        {
            await jobs.MarkDeadAsync(job, error, cancellationToken);
        }
        else
        {
            await jobs.RetryLaterAsync(job, error, clock.GetUtcNow().UtcDateTime.Add(Backoff(job.Attempts)), cancellationToken);
        }
        return isDead;
    }

    public Task<bool> RetryDeadAsync(string jobId, CancellationToken cancellationToken) =>
        jobs.RetryDeadAsync(jobId, clock.GetUtcNow().UtcDateTime, cancellationToken);

    /// <summary>True when a job of <paramref name="type"/> is waiting in the queue (not yet running).</summary>
    public Task<bool> HasPendingAsync(string type, CancellationToken cancellationToken) =>
        jobs.HasPendingAsync(type, cancellationToken);

    public Task<List<Job>> ListAsync(JobStatus? status, int limit, CancellationToken cancellationToken) =>
        jobs.ListAsync(status, limit, cancellationToken);

    internal static TimeSpan Backoff(int attempts)
    {
        var seconds = 5 * Math.Pow(2, Math.Max(0, attempts - 1));
        return TimeSpan.FromSeconds(Math.Min(seconds, MaxBackoff.TotalSeconds));
    }
}
