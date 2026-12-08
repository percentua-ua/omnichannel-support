using Microsoft.Extensions.Options;
using MongoDB.Driver;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Mongo;

namespace SupportHub.DataLayer.Repositories;

internal sealed class AuthSessionRepository(IMongoClient client, IOptions<AuthStoreOptions> options) : IAuthSessionRepository
{
    private const string SessionsCollection = "auth_sessions";
    private const string TokensCollection = "auth_tokens";

    private IMongoDatabase Database => client.GetDatabase(options.Value.Database);
    private IMongoCollection<AuthSession> Sessions => Database.GetCollection<AuthSession>(SessionsCollection);
    private IMongoCollection<AuthToken> Tokens => Database.GetCollection<AuthToken>(TokensCollection);

    public async Task CreateIndexesAsync(CancellationToken cancellationToken)
    {
        await Sessions.Indexes.CreateManyAsync(
        [
            new CreateIndexModel<AuthSession>(Builders<AuthSession>.IndexKeys.Ascending(x => x.ExpiresAt),
                new CreateIndexOptions { Name = "expiresAt_ttl", ExpireAfter = TimeSpan.Zero }),
            new CreateIndexModel<AuthSession>(Builders<AuthSession>.IndexKeys.Ascending(x => x.Email),
                new CreateIndexOptions { Name = "email" })
        ], cancellationToken);
        await Tokens.Indexes.CreateManyAsync(
        [
            new CreateIndexModel<AuthToken>(Builders<AuthToken>.IndexKeys.Ascending(x => x.ExpiresAt),
                new CreateIndexOptions { Name = "expiresAt_ttl", ExpireAfter = TimeSpan.Zero }),
            new CreateIndexModel<AuthToken>(Builders<AuthToken>.IndexKeys.Ascending(x => x.SessionId),
                new CreateIndexOptions { Name = "sessionId" })
        ], cancellationToken);
    }

    public Task InsertSessionAsync(AuthSession session, CancellationToken cancellationToken) =>
        Sessions.InsertOneAsync(session, cancellationToken: cancellationToken);

    public async Task<AuthSession?> GetSessionAsync(string id, CancellationToken cancellationToken) =>
        await Sessions.Find(x => x.Id == id).FirstOrDefaultAsync(cancellationToken);

    public Task InsertTokensAsync(IReadOnlyList<AuthToken> tokens, CancellationToken cancellationToken) =>
        Tokens.InsertManyAsync(tokens, cancellationToken: cancellationToken);

    public async Task<AuthToken?> GetTokenAsync(string hash, CancellationToken cancellationToken) =>
        await Tokens.Find(x => x.Hash == hash).FirstOrDefaultAsync(cancellationToken);

    public async Task<bool> TryMarkRotatedAsync(string hash, DateTime rotatedAt, CancellationToken cancellationToken)
    {
        var result = await Tokens.UpdateOneAsync(
            x => x.Hash == hash && x.RotatedAt == null,
            Builders<AuthToken>.Update.Set(x => x.RotatedAt, rotatedAt),
            cancellationToken: cancellationToken);
        return result.ModifiedCount == 1;
    }

    public Task SetLastUsedAsync(string sessionId, DateTime lastUsedAt, CancellationToken cancellationToken) =>
        Sessions.UpdateOneAsync(x => x.Id == sessionId, Builders<AuthSession>.Update.Set(x => x.LastUsedAt, lastUsedAt),
            cancellationToken: cancellationToken);

    public Task SetExpiresAtAsync(string sessionId, DateTime expiresAt, CancellationToken cancellationToken) =>
        Sessions.UpdateOneAsync(x => x.Id == sessionId, Builders<AuthSession>.Update.Set(x => x.ExpiresAt, expiresAt),
            cancellationToken: cancellationToken);

    public async Task<bool> RevokeAsync(string sessionId, string reason, DateTime revokedAt, CancellationToken cancellationToken)
    {
        var result = await Sessions.UpdateOneAsync(
            x => x.Id == sessionId && x.RevokedAt == null,
            Builders<AuthSession>.Update.Set(x => x.RevokedAt, revokedAt).Set(x => x.RevokedReason, reason),
            cancellationToken: cancellationToken);
        await Tokens.DeleteManyAsync(x => x.SessionId == sessionId, cancellationToken);
        return result.ModifiedCount == 1;
    }

    public async Task<int> RevokeByEmailAsync(string email, string reason, DateTime revokedAt, CancellationToken cancellationToken)
    {
        var ids = await Sessions.Find(x => x.Email == email && x.RevokedAt == null).Project(x => x.Id).ToListAsync(cancellationToken);
        var revoked = 0;
        foreach (var id in ids)
        {
            revoked += await RevokeAsync(id, reason, revokedAt, cancellationToken) ? 1 : 0;
        }
        return revoked;
    }

    public Task<List<AuthSession>> ListActiveAsync(DateTime now, CancellationToken cancellationToken) =>
        Sessions.Find(x => x.RevokedAt == null && x.ExpiresAt > now).SortByDescending(x => x.LastUsedAt).ToListAsync(cancellationToken);
}
