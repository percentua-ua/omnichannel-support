using MongoDB.Driver;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Mongo;
using SupportHub.DataLayer.Transactions;

namespace SupportHub.DataLayer.Repositories;

internal sealed class ContactRepository(MongoContext context) : IContactRepository
{
    public async Task<Contact?> GetAsync(string id, CancellationToken cancellationToken) =>
        await context.Contacts.Find(x => x.Id == id).FirstOrDefaultAsync(cancellationToken);

    public Task<Contact> UpsertByIdentityAsync(
        ContactIdentity identity, string displayName, DateTime now, IDbSession session, CancellationToken cancellationToken)
    {
        var filter = Builders<Contact>.Filter.ElemMatch(
            x => x.Identities,
            i => i.Channel == identity.Channel && i.ExternalId == identity.ExternalId);
        var update = Builders<Contact>.Update
            .SetOnInsert(x => x.Identities, [identity])
            .SetOnInsert(x => x.CreatedAt, now)
            .Set(x => x.DisplayName, displayName)
            .Set(x => x.UpdatedAt, now);

        return context.Contacts.FindOneAndUpdateAsync(session.Handle(), filter, update, new FindOneAndUpdateOptions<Contact>
        {
            IsUpsert = true,
            ReturnDocument = ReturnDocument.After
        }, cancellationToken);
    }

    public Task DeleteAsync(string id, IDbSession session, CancellationToken cancellationToken) =>
        context.Contacts.DeleteOneAsync(session.Handle(), x => x.Id == id, cancellationToken: cancellationToken);
}
