using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Repositories;

namespace SupportHub.IntegrationTests;

/// <summary>The MongoDB session store (the API tests use an in-memory one).</summary>
[Collection(MongoCollection.Name)]
public sealed class AuthSessionRepositoryTests(MongoFixture mongo)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    [Trait("Req", "AUTH-004")]
    [Trait("Req", "AUTH-027")]
    public async Task Sessions_rotate_and_revoke_with_their_tokens_in_a_shared_database()
    {
        var database = $"supporthub_auth_test_{Guid.NewGuid():N}";
        await using var app = await mongo.CreateAppAsync(settings => settings["Auth:Database"] = database);
        var store = app.Services.GetRequiredService<IAuthSessionRepository>();
        var now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        await store.CreateIndexesAsync(Ct);

        await store.InsertSessionAsync(Session("s1", "op@example.test", now), Ct);
        await store.InsertSessionAsync(Session("s2", "op@example.test", now), Ct);
        await store.InsertTokensAsync([Token("h1", "s1", AuthTokenKind.Refresh, now), Token("h2", "s1", AuthTokenKind.Access, now)], Ct);

        Assert.True(await store.TryMarkRotatedAsync("h1", now, Ct));
        Assert.False(await store.TryMarkRotatedAsync("h1", now, Ct));
        Assert.Equal(now, (await store.GetTokenAsync("h1", Ct))!.RotatedAt);
        Assert.Equal(2, (await store.ListActiveAsync(now, Ct)).Count);

        Assert.True(await store.RevokeAsync("s1", "test", now, Ct));
        Assert.False(await store.RevokeAsync("s1", "test", now, Ct));
        Assert.Null(await store.GetTokenAsync("h2", Ct));
        Assert.Equal(1, await store.RevokeByEmailAsync("op@example.test", "test", now, Ct));
        Assert.Empty(await store.ListActiveAsync(now, Ct));

        var client = app.Services.GetRequiredService<IMongoClient>();
        var indexes = await (await client.GetDatabase(database).GetCollection<BsonDocument>("auth_tokens").Indexes.ListAsync(Ct)).ToListAsync(Ct);
        Assert.Contains(indexes, i => i["name"] == "expiresAt_ttl" && i["expireAfterSeconds"].ToInt64() == 0);
        await client.DropDatabaseAsync(database, Ct);
    }

    private static AuthSession Session(string id, string email, DateTime now) =>
        new() { Id = id, Email = email, Name = "Invented", UserAgent = "tests", CreatedAt = now, LastUsedAt = now, ExpiresAt = now.AddDays(7) };

    private static AuthToken Token(string hash, string sessionId, AuthTokenKind kind, DateTime now) =>
        new() { Hash = hash, SessionId = sessionId, Kind = kind, CreatedAt = now, ExpiresAt = now.AddMinutes(15) };
}
