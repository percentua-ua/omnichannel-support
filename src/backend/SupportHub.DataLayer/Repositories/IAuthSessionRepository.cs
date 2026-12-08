using SupportHub.DataLayer.Entities;

namespace SupportHub.DataLayer.Repositories;

/// <summary>Sign-in sessions and their token hashes in the shared auth database (<c>Auth:Database</c>), not a tenant database.</summary>
public interface IAuthSessionRepository
{
    Task CreateIndexesAsync(CancellationToken cancellationToken);

    Task InsertSessionAsync(AuthSession session, CancellationToken cancellationToken);

    Task<AuthSession?> GetSessionAsync(string id, CancellationToken cancellationToken);

    Task InsertTokensAsync(IReadOnlyList<AuthToken> tokens, CancellationToken cancellationToken);

    Task<AuthToken?> GetTokenAsync(string hash, CancellationToken cancellationToken);

    /// <summary>Marks a refresh token rotated; false when another request rotated it first.</summary>
    Task<bool> TryMarkRotatedAsync(string hash, DateTime rotatedAt, CancellationToken cancellationToken);

    Task SetLastUsedAsync(string sessionId, DateTime lastUsedAt, CancellationToken cancellationToken);

    Task SetExpiresAtAsync(string sessionId, DateTime expiresAt, CancellationToken cancellationToken);

    /// <summary>Revokes the session (if it is not revoked yet) and deletes its tokens; false when it was not active.</summary>
    Task<bool> RevokeAsync(string sessionId, string reason, DateTime revokedAt, CancellationToken cancellationToken);

    /// <summary>Revokes every active session of the email (case-insensitive); returns how many.</summary>
    Task<int> RevokeByEmailAsync(string email, string reason, DateTime revokedAt, CancellationToken cancellationToken);

    /// <summary>Sessions neither revoked nor expired at <paramref name="now"/>, most recently used first.</summary>
    Task<List<AuthSession>> ListActiveAsync(DateTime now, CancellationToken cancellationToken);
}
