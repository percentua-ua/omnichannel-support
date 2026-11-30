using System.Text.Json;
using MongoDB.Driver;
using SupportHub.Core.Domain;
using SupportHub.Infrastructure.Mongo;
using SupportHub.Infrastructure.Observability;

namespace SupportHub.Infrastructure.Jobs;

public static class JobTypes
{
    public const string SendReply = "send_reply";
    public const string KnowledgeSync = "knowledge_sync";
}

/// <summary>Durable job queue on the <c>jobs</c> collection: atomic claim, retries with backoff, dead-lettering.</summary>
public sealed class JobQueue(MongoContext context, TimeProvider clock)
{
    private static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromMinutes(10);

    public async Task<Job> EnqueueAsync<TPayload>(
        string type,
        TPayload payload,
        IClientSessionHandle? session,
        CancellationToken cancellationToken,
        int maxAttempts = 5)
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
            TraceParent = Telemetry.CurrentTraceParent()
        };

        if (session is null)
        {
            await context.Jobs.InsertOneAsync(job, cancellationToken: cancellationToken);
        }
        else
        {
            await context.Jobs.InsertOneAsync(session, job, cancellationToken: cancellationToken);
        }
        return job;
    }

    public static TPayload ReadPayload<TPayload>(Job job) =>
        JsonSerializer.Deserialize<TPayload>(job.Payload, PayloadJson)
        ?? throw new InvalidOperationException($"Job {job.Id} has an empty payload");

    /// <summary>Claims the next due job, including running jobs whose worker lease expired (crashed worker).</summary>
    public Task<Job?> ClaimNextAsync(string workerId, TimeSpan lease, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var filter = Builders<Job>.Filter.Or(
            Builders<Job>.Filter.Eq(x => x.Status, JobStatus.Pending) & Builders<Job>.Filter.Lte(x => x.RunAt, now),
            Builders<Job>.Filter.Eq(x => x.Status, JobStatus.Running) & Builders<Job>.Filter.Lt(x => x.LockedUntil, now));
        var update = Builders<Job>.Update
            .Set(x => x.Status, JobStatus.Running)
            .Set(x => x.LockedBy, workerId)
            .Set(x => x.LockedUntil, now.Add(lease))
            .Inc(x => x.Attempts, 1);

        return context.Jobs.FindOneAndUpdateAsync<Job?>(filter, update, new FindOneAndUpdateOptions<Job, Job?>
        {
            Sort = Builders<Job>.Sort.Ascending(x => x.RunAt),
            ReturnDocument = ReturnDocument.After
        }, cancellationToken);
    }

    public Task CompleteAsync(Job job, CancellationToken cancellationToken) =>
        context.Jobs.UpdateOneAsync(
            OwnedBy(job),
            Builders<Job>.Update
                .Set(x => x.Status, JobStatus.Done)
                .Set(x => x.CompletedAt, clock.GetUtcNow().UtcDateTime)
                .Set(x => x.LockedBy, null)
                .Set(x => x.LockedUntil, null),
            cancellationToken: cancellationToken);

    /// <param name="permanent">Retrying can't help: the job becomes dead right away (CHN-064).</param>
    /// <returns>True when the job ran out of attempts (or failed permanently) and is now dead.</returns>
    public async Task<bool> FailAsync(Job job, string error, CancellationToken cancellationToken, bool permanent = false)
    {
        var isDead = permanent || job.Attempts >= job.MaxAttempts;
        var update = Builders<Job>.Update
            .Set(x => x.LastError, error)
            .Set(x => x.LockedBy, null)
            .Set(x => x.LockedUntil, null);

        update = isDead
            ? update.Set(x => x.Status, JobStatus.Dead)
            : update.Set(x => x.Status, JobStatus.Pending).Set(x => x.RunAt, clock.GetUtcNow().UtcDateTime.Add(Backoff(job.Attempts)));

        await context.Jobs.UpdateOneAsync(OwnedBy(job), update, cancellationToken: cancellationToken);
        return isDead;
    }

    public async Task<bool> RetryDeadAsync(string jobId, CancellationToken cancellationToken)
    {
        var result = await context.Jobs.UpdateOneAsync(
            Builders<Job>.Filter.Eq(x => x.Id, jobId) & Builders<Job>.Filter.Eq(x => x.Status, JobStatus.Dead),
            Builders<Job>.Update
                .Set(x => x.Status, JobStatus.Pending)
                .Set(x => x.Attempts, 0)
                .Set(x => x.RunAt, clock.GetUtcNow().UtcDateTime),
            cancellationToken: cancellationToken);
        return result.ModifiedCount == 1;
    }

    public Task<bool> HasActiveAsync(string type, CancellationToken cancellationToken) =>
        context.Jobs
            .Find(x => x.Type == type && (x.Status == JobStatus.Pending || x.Status == JobStatus.Running))
            .AnyAsync(cancellationToken);

    public Task<List<Job>> ListAsync(JobStatus? status, int limit, CancellationToken cancellationToken)
    {
        var filter = status is null ? Builders<Job>.Filter.Empty : Builders<Job>.Filter.Eq(x => x.Status, status.Value);
        return context.Jobs.Find(filter).SortByDescending(x => x.CreatedAt).Limit(limit).ToListAsync(cancellationToken);
    }

    internal static TimeSpan Backoff(int attempts)
    {
        var seconds = 5 * Math.Pow(2, Math.Max(0, attempts - 1));
        return TimeSpan.FromSeconds(Math.Min(seconds, MaxBackoff.TotalSeconds));
    }

    private static FilterDefinition<Job> OwnedBy(Job job) =>
        Builders<Job>.Filter.Eq(x => x.Id, job.Id) & Builders<Job>.Filter.Eq(x => x.LockedBy, job.LockedBy);
}
