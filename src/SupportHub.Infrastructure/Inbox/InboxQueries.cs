using MongoDB.Driver;
using SupportHub.Core.Domain;
using SupportHub.Infrastructure.Mongo;

namespace SupportHub.Infrastructure.Inbox;

public sealed class InboxQueries(MongoContext context)
{
    public Task<List<Conversation>> ListConversationsAsync(
        ConversationStatus? status, DateTime? before, int limit, CancellationToken cancellationToken)
    {
        var filter = Builders<Conversation>.Filter.Empty;
        if (status is not null)
        {
            filter &= Builders<Conversation>.Filter.Eq(x => x.Status, status.Value);
        }
        if (before is not null)
        {
            filter &= Builders<Conversation>.Filter.Lt(x => x.LastMessageAt, before.Value);
        }

        return context.Conversations.Find(filter)
            .SortByDescending(x => x.LastMessageAt)
            .Limit(limit)
            .ToListAsync(cancellationToken);
    }

    public async Task<Conversation?> GetConversationAsync(string id, CancellationToken cancellationToken) =>
        await context.Conversations.Find(x => x.Id == id).FirstOrDefaultAsync(cancellationToken);

    /// <summary>Newest messages first, page by <paramref name="before"/>.</summary>
    public Task<List<Message>> ListMessagesAsync(string conversationId, DateTime? before, int limit, CancellationToken cancellationToken)
    {
        var filter = Builders<Message>.Filter.Eq(x => x.ConversationId, conversationId);
        if (before is not null)
        {
            filter &= Builders<Message>.Filter.Lt(x => x.SentAt, before.Value);
        }

        return context.Messages.Find(filter)
            .SortByDescending(x => x.SentAt)
            .Limit(limit)
            .ToListAsync(cancellationToken);
    }

    public async Task<Draft?> GetPendingDraftAsync(string conversationId, CancellationToken cancellationToken) =>
        await context.Drafts.Find(x => x.ConversationId == conversationId && x.Status == DraftStatus.Pending)
            .SortByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<Contact?> GetContactAsync(string id, CancellationToken cancellationToken) =>
        await context.Contacts.Find(x => x.Id == id).FirstOrDefaultAsync(cancellationToken);
}
