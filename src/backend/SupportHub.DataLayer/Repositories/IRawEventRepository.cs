using SupportHub.Common.Enums;
using SupportHub.DataLayer.Transactions;

namespace SupportHub.DataLayer.Repositories;

/// <summary>Raw channel payloads in <c>raw_events</c>, kept 90 days (TTL index) for debugging.</summary>
public interface IRawEventRepository
{
    /// <param name="rawJson">The payload as received; must be a JSON object.</param>
    /// <returns>The id of the stored event.</returns>
    Task<string> InsertAsync(
        ChannelType channel, string rawJson, DateTime receivedAt, IDbSession session, CancellationToken cancellationToken);

    Task DeleteAsync(IReadOnlyCollection<string> ids, IDbSession session, CancellationToken cancellationToken);
}
