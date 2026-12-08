using System.Linq.Expressions;
using MongoDB.Driver;
using SupportHub.Common.Enums;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Mongo;
using SupportHub.DataLayer.Transactions;

namespace SupportHub.DataLayer.Repositories;

internal sealed class MessageRepository(MongoContext context) : IMessageRepository
{
    public async Task<Message?> GetAsync(string id, CancellationToken cancellationToken) =>
        await context.Messages.Find(x => x.Id == id).FirstOrDefaultAsync(cancellationToken);

    public Task<bool> ExistsAsync(ChannelType channel, string externalId, CancellationToken cancellationToken) =>
        context.Messages.Find(x => x.Channel == channel && x.ExternalId == externalId).AnyAsync(cancellationToken);

    public Task<List<Message>> ListAsync(string conversationId, DateTime? before, int limit, CancellationToken cancellationToken)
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

    public Task InsertAsync(Message message, IDbSession session, CancellationToken cancellationToken) =>
        context.Messages.InsertOneAsync(session.Handle(), message, cancellationToken: cancellationToken);

    public Task<bool> HasMessagesAfterAsync(
        string conversationId, DateTime createdAfter, IDbSession? session, CancellationToken cancellationToken)
    {
        Expression<Func<Message, bool>> filter = x => x.ConversationId == conversationId && x.CreatedAt > createdAfter;
        var find = session.Handle() is { } handle ? context.Messages.Find(handle, filter) : context.Messages.Find(filter);
        return find.AnyAsync(cancellationToken);
    }

    public Task MarkSentAsync(string id, string externalId, DateTime sentAt, CancellationToken cancellationToken) =>
        context.Messages.UpdateOneAsync(
            x => x.Id == id,
            Builders<Message>.Update
                .Set(x => x.ExternalId, externalId)
                .Set(x => x.SentAt, sentAt)
                .Set(x => x.DeliveryStatus, DeliveryStatus.Sent)
                .Set(x => x.DeliveryError, null),
            cancellationToken: cancellationToken);

    public Task MarkFailedAsync(string id, string error, CancellationToken cancellationToken) =>
        context.Messages.UpdateOneAsync(
            x => x.Id == id,
            Builders<Message>.Update
                .Set(x => x.DeliveryStatus, DeliveryStatus.Failed)
                .Set(x => x.DeliveryError, error),
            cancellationToken: cancellationToken);

    public async Task<bool> SetAttachmentAsync(string id, int index, Attachment attachment, CancellationToken cancellationToken)
    {
        var result = await context.Messages.UpdateOneAsync(
            x => x.Id == id,
            Builders<Message>.Update.Set($"attachments.{index}", attachment),
            cancellationToken: cancellationToken);
        return result.MatchedCount > 0;
    }

    public async Task<DeletedMessages> DeleteByConversationAsync(string conversationId, IDbSession session, CancellationToken cancellationToken)
    {
        var handle = session.Handle();
        var references = await context.Messages.Find(handle, x => x.ConversationId == conversationId)
            .Project(x => new { x.Id, x.RawEventId })
            .ToListAsync(cancellationToken);
        await context.Messages.DeleteManyAsync(handle, x => x.ConversationId == conversationId, cancellationToken: cancellationToken);
        return new DeletedMessages(
            [.. references.Select(r => r.Id)],
            [.. references.Select(r => r.RawEventId).OfType<string>()]);
    }
}
