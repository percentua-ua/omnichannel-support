using MongoDB.Driver;
using SupportHub.Common.Enums;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Mongo;
using SupportHub.DataLayer.Transactions;

namespace SupportHub.DataLayer.Repositories;

internal sealed class JobRepository(MongoContext context) : IJobRepository
{
    public Task InsertAsync(Job job, IDbSession? session, CancellationToken cancellationToken) =>
        session.Handle() is { } handle
            ? context.Jobs.InsertOneAsync(handle, job, cancellationToken: cancellationToken)
            : context.Jobs.InsertOneAsync(job, cancellationToken: cancellationToken);

    public Task<Job?> ClaimNextAsync(string workerId, DateTime now, TimeSpan lockDuration, CancellationToken cancellationToken)
    {
        var filter = Builders<Job>.Filter.Or(
            Builders<Job>.Filter.Eq(x => x.Status, JobStatus.Pending) & Builders<Job>.Filter.Lte(x => x.RunAt, now),
            Builders<Job>.Filter.Eq(x => x.Status, JobStatus.Running) & Builders<Job>.Filter.Lt(x => x.LockedUntil, now));
        var update = Builders<Job>.Update
            .Set(x => x.Status, JobStatus.Running)
            .Set(x => x.LockedBy, workerId)
            .Set(x => x.LockedUntil, now.Add(lockDuration))
            .Inc(x => x.Attempts, 1);

        return context.Jobs.FindOneAndUpdateAsync<Job?>(filter, update, new FindOneAndUpdateOptions<Job, Job?>
        {
            Sort = Builders<Job>.Sort.Ascending(x => x.RunAt),
            ReturnDocument = ReturnDocument.After
        }, cancellationToken);
    }

    public async Task<bool> SetLockAsync(Job job, DateTime lockedUntil, CancellationToken cancellationToken)
    {
        var result = await context.Jobs.UpdateOneAsync(
            OwnedBy(job), Builders<Job>.Update.Set(x => x.LockedUntil, lockedUntil), cancellationToken: cancellationToken);
        if (result.MatchedCount == 1)
        {
            job.LockedUntil = lockedUntil;
        }
        return result.MatchedCount == 1;
    }

    public Task CompleteAsync(Job job, DateTime completedAt, CancellationToken cancellationToken) =>
        context.Jobs.UpdateOneAsync(
            OwnedBy(job),
            Builders<Job>.Update
                .Set(x => x.Status, JobStatus.Done)
                .Set(x => x.CompletedAt, completedAt)
                .Set(x => x.LockedBy, null)
                .Set(x => x.LockedUntil, null),
            cancellationToken: cancellationToken);

    public Task RetryLaterAsync(Job job, string error, DateTime runAt, CancellationToken cancellationToken) =>
        context.Jobs.UpdateOneAsync(
            OwnedBy(job),
            Released(error).Set(x => x.Status, JobStatus.Pending).Set(x => x.RunAt, runAt),
            cancellationToken: cancellationToken);

    public Task MarkDeadAsync(Job job, string error, CancellationToken cancellationToken) =>
        context.Jobs.UpdateOneAsync(
            OwnedBy(job),
            Released(error).Set(x => x.Status, JobStatus.Dead),
            cancellationToken: cancellationToken);

    public async Task<bool> RetryDeadAsync(string id, DateTime runAt, CancellationToken cancellationToken)
    {
        var result = await context.Jobs.UpdateOneAsync(
            Builders<Job>.Filter.Eq(x => x.Id, id) & Builders<Job>.Filter.Eq(x => x.Status, JobStatus.Dead),
            Builders<Job>.Update
                .Set(x => x.Status, JobStatus.Pending)
                .Set(x => x.Attempts, 0)
                .Set(x => x.RunAt, runAt),
            cancellationToken: cancellationToken);
        return result.ModifiedCount == 1;
    }

    public Task<bool> HasPendingAsync(string type, CancellationToken cancellationToken) =>
        context.Jobs.Find(x => x.Type == type && x.Status == JobStatus.Pending).AnyAsync(cancellationToken);

    public Task DeleteNotRunningForConversationAsync(string conversationId, IDbSession session, CancellationToken cancellationToken) =>
        context.Jobs.DeleteManyAsync(
            session.Handle(),
            x => x.ConversationId == conversationId && x.Status != JobStatus.Running,
            cancellationToken: cancellationToken);

    public Task<List<Job>> ListAsync(JobStatus? status, int limit, CancellationToken cancellationToken)
    {
        var filter = status is null ? Builders<Job>.Filter.Empty : Builders<Job>.Filter.Eq(x => x.Status, status.Value);
        return context.Jobs.Find(filter).SortByDescending(x => x.CreatedAt).Limit(limit).ToListAsync(cancellationToken);
    }

    private static UpdateDefinition<Job> Released(string error) =>
        Builders<Job>.Update
            .Set(x => x.LastError, error)
            .Set(x => x.LockedBy, null)
            .Set(x => x.LockedUntil, null);

    private static FilterDefinition<Job> OwnedBy(Job job) =>
        Builders<Job>.Filter.Eq(x => x.Id, job.Id) & Builders<Job>.Filter.Eq(x => x.LockedBy, job.LockedBy);
}
