using MongoDB.Driver;
using SupportHub.Common.Enums;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Mongo;
using SupportHub.DataLayer.Transactions;

namespace SupportHub.DataLayer.Repositories;

internal sealed class DraftRepository(MongoContext context) : IDraftRepository
{
    public async Task<Draft?> GetAsync(string id, CancellationToken cancellationToken) =>
        await context.Drafts.Find(x => x.Id == id).FirstOrDefaultAsync(cancellationToken);

    public Task<bool> ExistsAsync(string id, CancellationToken cancellationToken) =>
        context.Drafts.Find(x => x.Id == id).AnyAsync(cancellationToken);

    public async Task<Draft?> GetPendingAsync(string conversationId, CancellationToken cancellationToken) =>
        await context.Drafts.Find(x => x.ConversationId == conversationId && x.Status == DraftStatus.Pending)
            .SortByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public Task InsertAsync(Draft draft, IDbSession session, CancellationToken cancellationToken) =>
        context.Drafts.InsertOneAsync(session.Handle(), draft, cancellationToken: cancellationToken);

    public Task MarkPendingObsoleteAsync(string conversationId, IDbSession session, CancellationToken cancellationToken) =>
        context.Drafts.UpdateManyAsync(
            session.Handle(),
            x => x.ConversationId == conversationId && x.Status == DraftStatus.Pending,
            Builders<Draft>.Update.Set(x => x.Status, DraftStatus.Obsolete),
            cancellationToken: cancellationToken);

    public async Task<bool> TryApproveAsync(
        string id, DraftStatus status, string finalText, DateTime reviewedAt, IDbSession session, CancellationToken cancellationToken)
    {
        var result = await context.Drafts.UpdateOneAsync(
            session.Handle(),
            x => x.Id == id && x.Status == DraftStatus.Pending,
            Builders<Draft>.Update
                .Set(x => x.Status, status)
                .Set(x => x.FinalText, finalText)
                .Set(x => x.ReviewedAt, reviewedAt),
            cancellationToken: cancellationToken);
        return result.ModifiedCount == 1;
    }

    public async Task<bool> TryRejectAsync(string id, string? reason, DateTime reviewedAt, CancellationToken cancellationToken)
    {
        var result = await context.Drafts.UpdateOneAsync(
            x => x.Id == id && x.Status == DraftStatus.Pending,
            Builders<Draft>.Update
                .Set(x => x.Status, DraftStatus.Rejected)
                .Set(x => x.RejectReason, reason)
                .Set(x => x.ReviewedAt, reviewedAt),
            cancellationToken: cancellationToken);
        return result.ModifiedCount == 1;
    }

    public Task DeleteByConversationAsync(string conversationId, IDbSession session, CancellationToken cancellationToken) =>
        context.Drafts.DeleteManyAsync(session.Handle(), x => x.ConversationId == conversationId, cancellationToken: cancellationToken);
}
