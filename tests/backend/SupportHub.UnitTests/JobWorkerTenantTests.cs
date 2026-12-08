using System.Collections.Concurrent;
using Microsoft.Extensions.Configuration;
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

public sealed class JobWorkerTenantTests
{
    private const string SlowJob = "invented_slow";
    private const string FastJob = "invented_fast";

    private sealed class Handler(string type, Func<CancellationToken, Task> run) : IJobHandler
    {
        public string JobType => type;
        public TimeSpan Timeout => TimeSpan.FromMinutes(30);
        public Task HandleAsync(Job job, CancellationToken cancellationToken) => run(cancellationToken);
    }

    /// <summary>One job per tenant, claimed once, kept in memory instead of the tenant's database.</summary>
    private sealed class OneJobPerTenantRepository(ITenantContext tenantContext, Dictionary<string, string> jobTypeByTenant) : IJobRepository
    {
        private readonly ConcurrentDictionary<string, bool> _claimed = new();

        public Task<Job?> ClaimNextAsync(string workerId, DateTime now, TimeSpan lockDuration, CancellationToken cancellationToken)
        {
            var tenantId = tenantContext.Current.Id;
            Job? job = _claimed.TryAdd(tenantId, true)
                ? new Job { Id = tenantId, Type = jobTypeByTenant[tenantId], Status = JobStatus.Running, Attempts = 1, MaxAttempts = 5 }
                : null;
            return Task.FromResult(job);
        }

        public Task<bool> SetLockAsync(Job claimed, DateTime lockedUntil, CancellationToken cancellationToken) => Task.FromResult(true);
        public Task CompleteAsync(Job claimed, DateTime completedAt, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task InsertAsync(Job job, IDbSession? session, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task RetryLaterAsync(Job job, string error, DateTime runAt, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task MarkDeadAsync(Job job, string error, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> RetryDeadAsync(string id, DateTime runAt, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<bool> HasPendingAsync(string type, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task DeleteNotRunningForConversationAsync(string conversationId, IDbSession session, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<List<Job>> ListAsync(JobStatus? status, int limit, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    [Fact]
    [Trait("Req", "TEN-050")]
    [Trait("Req", "JOB-007")]
    public async Task A_slow_job_of_one_tenant_does_not_block_another_tenant()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Tenants:bags:Name"] = "Mira Bags",
            ["Tenants:bags:Mongo:Database"] = "supporthub_bags",
            ["Tenants:perfume:Name"] = "Aroma Lane",
            ["Tenants:perfume:Mongo:Database"] = "supporthub_perfume"
        }).Build();
        var tenants = TenantSettings.Load(configuration, AppContext.BaseDirectory);
        var tenantContext = new TenantContext();
        var repository = new OneJobPerTenantRepository(tenantContext, new() { ["bags"] = SlowJob, ["perfume"] = FastJob });
        var fastRan = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var slow = new Handler(SlowJob, ct => Task.Delay(Timeout.Infinite, ct));
        var fast = new Handler(FastJob, _ =>
        {
            fastRan.TrySetResult();
            return Task.CompletedTask;
        });
        using var worker = new JobWorker(
            new JobQueue(repository, new FakeTimeProvider()), [slow, fast], tenants, tenantContext, NullLogger<JobWorker>.Instance);

        await worker.StartAsync(TestContext.Current.CancellationToken);
        try
        {
            // bags (first in the tenant list) is stuck in its job for as long as the test runs.
            await fastRan.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }
    }
}
