using MongoDB.Driver;
using SupportHub.Common.Enums;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Mongo;
using SupportHub.DataLayer.Transactions;

namespace SupportHub.DataLayer.Repositories;

internal sealed class ConversationRepository(MongoContext context) : IConversationRepository
{
    public async Task<Conversation?> GetAsync(string id, CancellationToken cancellationToken) =>
        await context.Conversations.Find(x => x.Id == id).FirstOrDefaultAsync(cancellationToken);

    public Task<List<Conversation>> ListAsync(ConversationStatus? status, DateTime? before, int limit, CancellationToken cancellationToken)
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

    public Task<Conversation> UpsertForInboundAsync(InboundActivity activity, IDbSession session, CancellationToken cancellationToken)
    {
        var filter = Builders<Conversation>.Filter.Eq(x => x.Channel, activity.Channel)
                     & Builders<Conversation>.Filter.Eq(x => x.ExternalChatId, activity.ExternalChatId);
        var update = Builders<Conversation>.Update
            .SetOnInsert(x => x.ContactId, activity.ContactId)
            .SetOnInsert(x => x.CreatedAt, activity.Now)
            .Set(x => x.Title, activity.Title)
            .Set(x => x.Status, ConversationStatus.WaitingOperator)
            .Max(x => x.LastMessageAt, activity.SentAt)
            .Max(x => x.LastInboundAt, activity.SentAt)
            .Set(x => x.LastMessagePreview, activity.Preview)
            .Inc(x => x.UnreadCount, 1)
            .Set(x => x.DraftDueAt, activity.DraftDueAt)
            .Set(x => x.DraftTraceParent, activity.DraftTraceParent);

        return context.Conversations.FindOneAndUpdateAsync(session.Handle(), filter, update, new FindOneAndUpdateOptions<Conversation>
        {
            IsUpsert = true,
            ReturnDocument = ReturnDocument.After
        }, cancellationToken);
    }

    public Task RecordOutboundAsync(string id, DateTime at, string preview, IDbSession session, CancellationToken cancellationToken) =>
        context.Conversations.UpdateOneAsync(
            session.Handle(),
            x => x.Id == id,
            Builders<Conversation>.Update
                .Set(x => x.Status, ConversationStatus.WaitingCustomer)
                .Set(x => x.LastMessageAt, at)
                .Set(x => x.LastMessagePreview, preview)
                .Set(x => x.UnreadCount, 0)
                .Set(x => x.DraftDueAt, null),
            cancellationToken: cancellationToken);

    public Task<Conversation?> ClaimDueDraftAsync(DateTime now, TimeSpan lease, CancellationToken cancellationToken)
    {
        var filter = Builders<Conversation>.Filter.Lte(x => x.DraftDueAt, now)
                     & Builders<Conversation>.Filter.Or(
                         Builders<Conversation>.Filter.Eq(x => x.DraftLockedUntil, null),
                         Builders<Conversation>.Filter.Lt(x => x.DraftLockedUntil, now));
        // DraftTraceParent is kept: the returned document carries it to draft generation, and the next inbound
        // message overwrites it.
        var update = Builders<Conversation>.Update
            .Set(x => x.DraftDueAt, null)
            .Set(x => x.DraftLockedUntil, now.Add(lease));

        return context.Conversations.FindOneAndUpdateAsync<Conversation?>(filter, update, new FindOneAndUpdateOptions<Conversation, Conversation?>
        {
            Sort = Builders<Conversation>.Sort.Ascending(x => x.DraftDueAt),
            ReturnDocument = ReturnDocument.After
        }, cancellationToken);
    }

    public Task ReleaseDraftLockAsync(string id, string? error, CancellationToken cancellationToken) =>
        context.Conversations.UpdateOneAsync(
            x => x.Id == id,
            Builders<Conversation>.Update
                .Set(x => x.DraftLockedUntil, null)
                .Set(x => x.LastDraftError, error),
            cancellationToken: cancellationToken);

    public async Task<bool> ScheduleDraftAsync(string id, DateTime dueAt, CancellationToken cancellationToken)
    {
        var result = await context.Conversations.UpdateOneAsync(
            x => x.Id == id,
            Builders<Conversation>.Update
                .Set(x => x.DraftDueAt, dueAt)
                .Set(x => x.LastDraftError, null),
            cancellationToken: cancellationToken);
        return result.MatchedCount == 1;
    }

    public async Task<bool> SetStatusAsync(string id, ConversationStatus status, CancellationToken cancellationToken)
    {
        var result = await context.Conversations.UpdateOneAsync(
            x => x.Id == id,
            Builders<Conversation>.Update.Set(x => x.Status, status),
            cancellationToken: cancellationToken);
        return result.MatchedCount == 1;
    }

    public async Task<bool> MarkReadAsync(string id, CancellationToken cancellationToken)
    {
        var result = await context.Conversations.UpdateOneAsync(
            x => x.Id == id,
            Builders<Conversation>.Update.Set(x => x.UnreadCount, 0),
            cancellationToken: cancellationToken);
        return result.MatchedCount == 1;
    }
}
