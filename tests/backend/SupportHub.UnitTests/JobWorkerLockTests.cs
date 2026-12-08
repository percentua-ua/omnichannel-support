using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using SupportHub.Common.Enums;
using SupportHub.Common.Tenancy;
using SupportHub.Core.Jobs;
using SupportHub.Core.Tenancy;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Repositories;
using SupportHub.DataLayer.Transactions;

namespace SupportHub.UnitTests;

[Trait("Req", "JOB-004")]
public sealed class JobWorkerLockTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    private sealed class Handler(string type, TimeSpan timeout) : IJobHandler
    {
        public string JobType => type;
        public TimeSpan Timeout => timeout;
        public DateTime? LockedUntilWhileRunning { get; private set; }
        public Job? Seen { get; private set; }

        public Task HandleAsync(Job job, CancellationToken cancellationToken)
        {
            Seen = job;
            LockedUntilWhileRunning = job.LockedUntil;
            return Task.CompletedTask;
        }
    }

    /// <summary>One job in memory; records the lock the worker sets.</summary>
    private sealed class OneJobRepository(Job job) : IJobRepository
    {
        public TimeSpan? ClaimLock { get; private set; }

        public Task<Job?> ClaimNextAsync(string workerId, DateTime now, TimeSpan lockDuration, CancellationToken cancellationToken)
        {
            ClaimLock = lockDuration;
            job.Status = JobStatus.Running;
            job.LockedBy = workerId;
            job.LockedUntil = now + lockDuration;
            job.Attempts++;
            return Task.FromResult<Job?>(job);
        }

        public Task<bool> SetLockAsync(Job claimed, DateTime lockedUntil, CancellationToken cancellationToken)
        {
            claimed.LockedUntil = lockedUntil;
            return Task.FromResult(true);
        }

        public Task CompleteAsync(Job claimed, DateTime completedAt, CancellationToken cancellationToken)
        {
            claimed.Status = JobStatus.Done;
            return Task.CompletedTask;
        }

        public Task InsertAsync(Job job, IDbSession? session, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task RetryLaterAsync(Job job, string error, DateTime runAt, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task MarkDeadAsync(Job job, string error, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> RetryDeadAsync(string id, DateTime runAt, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> HasPendingAsync(string type, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task DeleteNotRunningForConversationAsync(string conversationId, IDbSession session, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<List<Job>> ListAsync(JobStatus? status, int limit, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    [Fact]
    public async Task A_reply_is_locked_for_its_own_timeout_not_for_the_longest_job_type()
    {
        var job = new Job { Id = "j1", Type = JobTypes.SendReply, Status = JobStatus.Pending, MaxAttempts = 5 };
        var repository = new OneJobRepository(job);
        var sendReply = new Handler(JobTypes.SendReply, TimeSpan.FromSeconds(60));
        var knowledgeSync = new Handler(JobTypes.KnowledgeSync, TimeSpan.FromMinutes(30));
        var worker = new JobWorker(
            new JobQueue(repository, new FakeTimeProvider(Now)), [sendReply, knowledgeSync], TenantSettings.None, new TenantContext(), NullLogger<JobWorker>.Instance);

        Assert.True(await worker.RunNextAsync(TestContext.Current.CancellationToken));

        Assert.Equal(TimeSpan.FromMinutes(1), repository.ClaimLock);
        Assert.Equal(Now.UtcDateTime.AddSeconds(90), sendReply.LockedUntilWhileRunning);
        Assert.Null(knowledgeSync.Seen);
        Assert.Equal(JobStatus.Done, job.Status);
    }
}
