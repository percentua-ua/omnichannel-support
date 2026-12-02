using System.Diagnostics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SupportHub.Common.Observability;
using SupportHub.Common.Tenancy;
using SupportHub.Core.Integrations;
using SupportHub.Core.Tenancy;
using SupportHub.DataLayer.Entities;

namespace SupportHub.Core.Jobs;

internal sealed class JobWorker(
    JobQueue queue,
    IEnumerable<IJobHandler> handlers,
    TenantSettings tenants,
    ITenantContext tenantContext,
    ILogger<JobWorker> logger) : BackgroundService
{
    private static readonly TimeSpan IdleDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ErrorDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan LockMargin = TimeSpan.FromSeconds(30);

    /// <summary>Held only between claiming a job and looking up its handler, which sets the real lock.</summary>
    private static readonly TimeSpan ClaimLock = TimeSpan.FromMinutes(1);

    private readonly Dictionary<string, IJobHandler> _handlers = handlers.ToDictionary(h => h.JobType);
    private readonly string _workerId = $"{Environment.MachineName}:{Environment.ProcessId}:{Guid.NewGuid():N}";

    /// <summary>One loop per tenant, inside its tenant's database, so one tenant's long or failing jobs never hold up another's.</summary>
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(tenants.All.Select(tenant => LoopAsync(tenant, stoppingToken)));

    private async Task LoopAsync(TenantInfo tenant, CancellationToken stoppingToken)
    {
        using var entered = tenantContext.Enter(tenant);
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var delay = TimeSpan.Zero;
                try
                {
                    if (!await RunNextAsync(stoppingToken))
                    {
                        delay = IdleDelay;
                    }
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(ex, "Job loop failed for tenant {TenantId}; retrying shortly", tenant.Id);
                    delay = ErrorDelay;
                }
                if (delay > TimeSpan.Zero)
                {
                    await Task.Delay(delay, stoppingToken);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    /// <summary>Runs the next due job of the current tenant.</summary>
    /// <returns>False when no job was due.</returns>
    internal async Task<bool> RunNextAsync(CancellationToken stoppingToken)
    {
        var job = await queue.ClaimNextAsync(_workerId, ClaimLock, stoppingToken);
        if (job is null)
        {
            return false;
        }
        await RunAsync(job, stoppingToken);
        return true;
    }

    private async Task RunAsync(Job job, CancellationToken stoppingToken)
    {
        // Every attempt is its own span inside the trace of the operation that queued the job.
        using var activity = Telemetry.StartFrom($"job {job.Type}", ActivityKind.Consumer, job.TraceParent);
        activity?.SetTag("supporthub.job_id", job.Id);
        activity?.SetTag("supporthub.job_type", job.Type);
        activity?.SetTag("supporthub.job.attempt", job.Attempts);
        using var scope = logger.BeginScope(new Dictionary<string, object>
        {
            ["JobId"] = job.Id,
            ["JobType"] = job.Type
        });

        if (!_handlers.TryGetValue(job.Type, out var handler))
        {
            await FailAsync(job, null, $"No handler registered for job type '{job.Type}'", stoppingToken);
            return;
        }

        if (job.Attempts > job.MaxAttempts)
        {
            // Reclaimed after its worker crashed on the last attempt.
            await FailAsync(job, handler, job.LastError ?? "Worker lock expired", stoppingToken);
            return;
        }

        // Each job type is locked for as long as its own handler may take (JOB-004): a crashed send_reply is retried
        // after about 90 seconds, while a knowledge sync keeps its job for 30 minutes.
        if (!await queue.SetLockAsync(job, handler.Timeout + LockMargin, stoppingToken))
        {
            logger.LogWarning("Job {JobId} ({JobType}) was taken over by another worker before it started", job.Id, job.Type);
            return;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        timeout.CancelAfter(handler.Timeout);
        try
        {
            await handler.HandleAsync(job, timeout.Token);
            await queue.CompleteAsync(job, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (PermanentDeliveryException ex)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            logger.LogWarning("Job {JobId} ({JobType}) failed permanently: {Error}", job.Id, job.Type, ex.Message);
            await FailAsync(job, handler, ex.Message, stoppingToken, permanent: true);
        }
        catch (Exception ex)
        {
            var error = timeout.IsCancellationRequested ? $"Timed out after {handler.Timeout}" : ex.Message;
            activity?.SetStatus(ActivityStatusCode.Error, error);
            logger.LogWarning(ex, "Job {JobId} ({JobType}) attempt {Attempt} failed", job.Id, job.Type, job.Attempts);
            await FailAsync(job, handler, error, stoppingToken);
        }
    }

    private async Task FailAsync(Job job, IJobHandler? handler, string error, CancellationToken ct, bool permanent = false)
    {
        var isDead = await queue.FailAsync(job, error, ct, permanent);
        if (isDead && handler is not null)
        {
            logger.LogError("Job {JobId} ({JobType}) is dead: {Error}", job.Id, job.Type, error);
            await handler.OnDeadAsync(job, error, ct);
        }
    }
}
