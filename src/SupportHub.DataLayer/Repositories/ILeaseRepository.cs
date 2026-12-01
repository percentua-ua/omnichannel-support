namespace SupportHub.DataLayer.Repositories;

/// <summary>Named leases for singleton work across instances (e.g. the Telegram poller).</summary>
public interface ILeaseRepository
{
    /// <summary>Acquires or renews the lease. Returns false while another owner holds an unexpired lease.</summary>
    Task<bool> TryAcquireAsync(string name, string owner, TimeSpan ttl, CancellationToken cancellationToken);

    Task ReleaseAsync(string name, string owner, CancellationToken cancellationToken);
}
