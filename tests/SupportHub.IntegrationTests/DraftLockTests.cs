using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using SupportHub.Common.Enums;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Repositories;
using SupportHub.DataLayer.Transactions;

namespace SupportHub.IntegrationTests;

[Collection(MongoCollection.Name)]
public sealed class DraftLockTests(MongoFixture mongo)
{
    [Fact]
    [Trait("Req", "DRF-001")]
    public async Task Only_the_owner_renews_or_releases_and_an_expired_lock_can_be_taken_over()
    {
        await using var app = await mongo.CreateAppAsync();
        var ct = TestContext.Current.CancellationToken;
        var conversations = app.Services.GetRequiredService<IConversationRepository>();
        var now = app.Clock.GetUtcNow().UtcDateTime;
        await app.Mongo.Conversations.InsertOneAsync(new Conversation
        {
            ContactId = "6740a1b2c3d4e5f601234568",
            Channel = ChannelType.Telegram,
            ExternalChatId = "1",
            Status = ConversationStatus.WaitingOperator,
            DraftDueAt = now
        }, cancellationToken: ct);
        var lockFor = TimeSpan.FromMinutes(1);

        var claimed = await conversations.ClaimDueDraftAsync(now, lockFor, "A", ct);
        Assert.NotNull(claimed);
        Assert.True(await conversations.RenewDraftLockAsync(claimed.Id, "A", now.AddMinutes(1.5), ct));
        Assert.False(await conversations.RenewDraftLockAsync(claimed.Id, "B", now.AddMinutes(2), ct));

        // B arrives: the conversation is due again, but A's renewed lock keeps other workers away.
        await app.Mongo.Conversations.UpdateOneAsync(x => x.Id == claimed.Id,
            Builders<Conversation>.Update.Set(x => x.DraftDueAt, now.AddSeconds(30)), cancellationToken: ct);
        Assert.Null(await conversations.ClaimDueDraftAsync(now.AddMinutes(1), lockFor, "B", ct));

        // A stalls past its lock: B takes over, and A can neither renew nor release B's lock.
        Assert.NotNull(await conversations.ClaimDueDraftAsync(now.AddMinutes(2), lockFor, "B", ct));
        Assert.False(await conversations.RenewDraftLockAsync(claimed.Id, "A", now.AddMinutes(3), ct));
        await conversations.ReleaseDraftLockAsync(claimed.Id, "A", "late error", ct);

        var stored = await app.Mongo.Conversations.Find(x => x.Id == claimed.Id).SingleAsync(ct);
        Assert.Equal("B", stored.DraftLockedBy);
        Assert.Null(stored.LastDraftError);

        // Fencing at save time: inside a transaction only the current owner passes.
        var unitOfWork = app.Services.GetRequiredService<IUnitOfWork>();
        Assert.False(await unitOfWork.InTransactionAsync(
            (session, token) => conversations.RenewDraftLockAsync(claimed.Id, "A", now.AddMinutes(3), token, session), ct));
        Assert.True(await unitOfWork.InTransactionAsync(
            (session, token) => conversations.RenewDraftLockAsync(claimed.Id, "B", now.AddMinutes(3), token, session), ct));

        await conversations.ReleaseDraftLockAsync(claimed.Id, "B", null, ct);
        stored = await app.Mongo.Conversations.Find(x => x.Id == claimed.Id).SingleAsync(ct);
        Assert.Null(stored.DraftLockedBy);
        Assert.Null(stored.DraftLockedUntil);
    }
}
