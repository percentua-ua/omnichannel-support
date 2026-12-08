using System.Collections.Concurrent;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Repositories;

namespace SupportHub.ApiTests;

/// <summary>The session store without MongoDB (the Mongo one is covered by integration tests).</summary>
internal sealed class InMemoryAuthSessionRepository : IAuthSessionRepository
{
    private readonly ConcurrentDictionary<string, AuthSession> _sessions = new();
    private readonly ConcurrentDictionary<string, AuthToken> _tokens = new();
    private readonly Lock _gate = new();

    public IReadOnlyCollection<AuthToken> Tokens => [.. _tokens.Values];

    public Task CreateIndexesAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task InsertSessionAsync(AuthSession session, CancellationToken cancellationToken)
    {
        _sessions[session.Id] = session;
        return Task.CompletedTask;
    }

    public Task<AuthSession?> GetSessionAsync(string id, CancellationToken cancellationToken) =>
        Task.FromResult(_sessions.GetValueOrDefault(id));

    public Task InsertTokensAsync(IReadOnlyList<AuthToken> tokens, CancellationToken cancellationToken)
    {
        foreach (var token in tokens)
        {
            _tokens[token.Hash] = token;
        }
        return Task.CompletedTask;
    }

    public Task<AuthToken?> GetTokenAsync(string hash, CancellationToken cancellationToken)
    {
        // A copy, as a database read would return.
        var token = _tokens.GetValueOrDefault(hash);
        return Task.FromResult(token is null ? null : new AuthToken
        {
            Hash = token.Hash, SessionId = token.SessionId, Kind = token.Kind, CreatedAt = token.CreatedAt, ExpiresAt = token.ExpiresAt, RotatedAt = token.RotatedAt
        });
    }

    public Task<bool> TryMarkRotatedAsync(string hash, DateTime rotatedAt, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_tokens.GetValueOrDefault(hash) is not { RotatedAt: null } token)
            {
                return Task.FromResult(false);
            }
            token.RotatedAt = rotatedAt;
            return Task.FromResult(true);
        }
    }

    public Task SetLastUsedAsync(string sessionId, DateTime lastUsedAt, CancellationToken cancellationToken)
    {
        if (_sessions.GetValueOrDefault(sessionId) is { } session)
        {
            session.LastUsedAt = lastUsedAt;
        }
        return Task.CompletedTask;
    }

    public Task SetExpiresAtAsync(string sessionId, DateTime expiresAt, CancellationToken cancellationToken)
    {
        if (_sessions.GetValueOrDefault(sessionId) is { } session)
        {
            session.ExpiresAt = expiresAt;
        }
        return Task.CompletedTask;
    }

    public Task<bool> RevokeAsync(string sessionId, string reason, DateTime revokedAt, CancellationToken cancellationToken)
    {
        var revoked = false;
        lock (_gate)
        {
            if (_sessions.GetValueOrDefault(sessionId) is { RevokedAt: null } session)
            {
                session.RevokedAt = revokedAt;
                session.RevokedReason = reason;
                revoked = true;
            }
            foreach (var token in _tokens.Values.Where(t => t.SessionId == sessionId))
            {
                _tokens.TryRemove(token.Hash, out _);
            }
        }
        return Task.FromResult(revoked);
    }

    public async Task<int> RevokeByEmailAsync(string email, string reason, DateTime revokedAt, CancellationToken cancellationToken)
    {
        var revoked = 0;
        foreach (var session in _sessions.Values.Where(s => s.Email == email).ToList())
        {
            revoked += await RevokeAsync(session.Id, reason, revokedAt, cancellationToken) ? 1 : 0;
        }
        return revoked;
    }

    public Task<List<AuthSession>> ListActiveAsync(DateTime now, CancellationToken cancellationToken) =>
        Task.FromResult(_sessions.Values.Where(s => s.RevokedAt is null && s.ExpiresAt > now).OrderByDescending(s => s.LastUsedAt).ToList());
}
