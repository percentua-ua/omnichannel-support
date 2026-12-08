using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Transactions;

namespace SupportHub.DataLayer.Repositories;

public interface IContactRepository
{
    Task<Contact?> GetAsync(string id, CancellationToken cancellationToken);

    /// <summary>Finds the contact by its channel identity, creating it on first contact, and refreshes its display name.</summary>
    Task DeleteAsync(string id, IDbSession session, CancellationToken cancellationToken);

    Task<Contact> UpsertByIdentityAsync(
        ContactIdentity identity, string displayName, DateTime now, IDbSession session, CancellationToken cancellationToken);
}
