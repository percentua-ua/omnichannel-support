using SupportHub.Core.Domain;

namespace SupportHub.Infrastructure.Jobs;

public interface IJobHandler
{
    string JobType { get; }

    /// <summary>Upper bound for one attempt; the job lease is sized from it.</summary>
    TimeSpan Timeout => TimeSpan.FromMinutes(2);

    Task HandleAsync(Job job, CancellationToken cancellationToken);

    /// <summary>Called once when the job runs out of attempts.</summary>
    Task OnDeadAsync(Job job, string error, CancellationToken cancellationToken) => Task.CompletedTask;
}
