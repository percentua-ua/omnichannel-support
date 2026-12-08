using SupportHub.Common.Enums;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Transactions;

namespace SupportHub.DataLayer.Repositories;

/// <summary>Storage of the <c>jobs</c> collection. Retry and backoff rules live in the job queue that uses it.</summary>
public interface IJobRepository
{
    /// <summary>Sets <see cref="Job.Id"/> on <paramref name="job"/>.</summary>
    Task InsertAsync(Job job, IDbSession? session, CancellationToken cancellationToken);

    /// <summary>
    /// Claims the job due longest, including running jobs whose worker's lock expired (crashed worker): marks it running,
    /// owned by <paramref name="workerId"/> for <paramref name="lockDuration"/>, and counts the attempt.
    /// </summary>
    Task<Job?> ClaimNextAsync(string workerId, DateTime now, TimeSpan lockDuration, CancellationToken cancellationToken);

    /// <summary>Moves the job's lock expiry to <paramref name="lockedUntil"/>, if <paramref name="job"/>'s worker still owns it.</summary>
    /// <returns>False when another worker owns the job now.</returns>
    Task<bool> SetLockAsync(Job job, DateTime lockedUntil, CancellationToken cancellationToken);

    /// <summary>Marks the job done, if <paramref name="job"/>'s worker still owns it.</summary>
    Task CompleteAsync(Job job, DateTime completedAt, CancellationToken cancellationToken);

    /// <summary>Puts the job back in the queue for <paramref name="runAt"/>, if <paramref name="job"/>'s worker still owns it.</summary>
    Task RetryLaterAsync(Job job, string error, DateTime runAt, CancellationToken cancellationToken);

    /// <summary>Marks the job dead, if <paramref name="job"/>'s worker still owns it.</summary>
    Task MarkDeadAsync(Job job, string error, CancellationToken cancellationToken);

    /// <summary>Requeues a dead job with fresh attempts.</summary>
    /// <returns>False when the job is missing or not dead.</returns>
    Task<bool> RetryDeadAsync(string id, DateTime runAt, CancellationToken cancellationToken);

    /// <summary>True when a job of <paramref name="type"/> is waiting in the queue (pending, not yet running).</summary>
    Task<bool> HasPendingAsync(string type, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes every job of the conversation that is not running right now (pending, done or dead). Running jobs finish
    /// on their own and find nothing left to work on.
    /// </summary>
    Task DeleteNotRunningForConversationAsync(string conversationId, IDbSession session, CancellationToken cancellationToken);

    /// <summary>Newest first.</summary>
    Task<List<Job>> ListAsync(JobStatus? status, int limit, CancellationToken cancellationToken);
}
