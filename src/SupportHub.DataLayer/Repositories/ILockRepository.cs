namespace SupportHub.DataLayer.Repositories;

/// <summary>
/// Named locks for work that only one API instance may do at a time (e.g. scheduling the knowledge sync).
/// A lock expires on its own after its duration, so a crashed owner never blocks the others for long.
/// </summary>
public interface ILockRepository
{
    /// <summary>Acquires or renews the lock for <paramref name="duration"/>. Returns false while another owner holds an unexpired lock.</summary>
    Task<bool> TryAcquireAsync(string name, string owner, TimeSpan duration, CancellationToken cancellationToken);

    Task ReleaseAsync(string name, string owner, CancellationToken cancellationToken);
}
