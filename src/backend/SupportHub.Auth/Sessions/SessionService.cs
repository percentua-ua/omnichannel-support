using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using SupportHub.Common.Helpers;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Repositories;

namespace SupportHub.Auth;

/// <summary>
/// Opaque random tokens, stored only as SHA-256 hashes (AUTH-004..008). Every access token is checked against the store
/// on every request, so a revoked session or a user removed from configuration loses access at once.
/// </summary>
public sealed class SessionService(
    IAuthSessionRepository repository,
    AuthSettings settings,
    TimeProvider clock,
    SessionRevocationSignal revocations,
    ILogger<SessionService> logger)
{
    /// <summary>How long a just-rotated refresh token still yields an access token, for tabs that refreshed together.</summary>
    public static readonly TimeSpan RotationGrace = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan LastUsedPrecision = TimeSpan.FromMinutes(1);

    /// <summary>A new session for a configured user after Google sign-in; returns its refresh token.</summary>
    public async Task<IssuedTokens> StartAsync(string email, string name, string userAgent, CancellationToken cancellationToken)
    {
        var now = Now();
        var session = new AuthSession
        {
            Id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)),
            Email = email.Trim().ToLowerInvariant(),
            Name = name,
            UserAgent = userAgent.Length > 300 ? userAgent[..300] : userAgent,
            CreatedAt = now,
            LastUsedAt = now,
            ExpiresAt = now + settings.RefreshTokenLifetime
        };
        await repository.InsertSessionAsync(session, cancellationToken);
        var tokens = await IssueAsync(session.Id, withRefresh: true, now, cancellationToken);
        logger.LogInformation("Session {SessionId} started for {Email}", session.Id, PiiMasker.MaskEmail(email));
        return tokens;
    }

    public async Task<RefreshResult> RefreshAsync(string? refreshToken, CancellationToken cancellationToken)
    {
        var invalid = new RefreshResult(RefreshOutcome.Invalid, null);
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return invalid;
        }
        var now = Now();
        var hash = Hash(refreshToken);
        var token = await repository.GetTokenAsync(hash, cancellationToken);
        if (token is not { Kind: AuthTokenKind.Refresh } || token.ExpiresAt <= now)
        {
            return invalid;
        }
        var session = await ActiveSessionAsync(token.SessionId, now, cancellationToken);
        if (session is null)
        {
            return invalid;
        }

        if (token.RotatedAt is null && await repository.TryMarkRotatedAsync(hash, now, cancellationToken))
        {
            await repository.SetExpiresAtAsync(session.Id, now + settings.RefreshTokenLifetime, cancellationToken);
            return new RefreshResult(RefreshOutcome.Rotated, await IssueAsync(session.Id, withRefresh: true, now, cancellationToken));
        }

        // Rotated already, by this request's twin or a while ago.
        var rotatedAt = token.RotatedAt ?? now;
        if (now - rotatedAt <= RotationGrace)
        {
            return new RefreshResult(RefreshOutcome.AccessOnly, await IssueAsync(session.Id, withRefresh: false, now, cancellationToken));
        }
        await repository.RevokeAsync(session.Id, "refresh token reused", now, cancellationToken);
        revocations.Notify();
        logger.LogWarning("Refresh token of session {SessionId} ({Email}) was reused after rotation; the session is revoked",
            session.Id, PiiMasker.MaskEmail(session.Email));
        return new RefreshResult(RefreshOutcome.Reused, null);
    }

    /// <summary>The session of a valid access token, or null.</summary>
    public async Task<AuthSession?> ValidateAccessTokenAsync(string accessToken, CancellationToken cancellationToken)
    {
        var now = Now();
        var token = await repository.GetTokenAsync(Hash(accessToken), cancellationToken);
        if (token is not { Kind: AuthTokenKind.Access } || token.ExpiresAt <= now)
        {
            return null;
        }
        var session = await ActiveSessionAsync(token.SessionId, now, cancellationToken);
        if (session is not null && now - session.LastUsedAt >= LastUsedPrecision)
        {
            await repository.SetLastUsedAsync(session.Id, now, cancellationToken);
        }
        return session;
    }

    /// <summary>Ends the session the refresh token belongs to (logout); unknown tokens are ignored.</summary>
    public async Task LogoutAsync(string? refreshToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken) || await repository.GetTokenAsync(Hash(refreshToken), cancellationToken) is not { } token)
        {
            return;
        }
        if (await repository.RevokeAsync(token.SessionId, "signed out", Now(), cancellationToken))
        {
            revocations.Notify();
            logger.LogInformation("Session {SessionId} signed out", token.SessionId);
        }
    }

    public async Task<bool> RevokeAsync(string sessionId, string revokedBy, CancellationToken cancellationToken)
    {
        var revoked = await repository.RevokeAsync(sessionId, $"revoked by {revokedBy}", Now(), cancellationToken);
        if (revoked)
        {
            revocations.Notify();
            logger.LogInformation("Session {SessionId} revoked by {RevokedBy}", sessionId, PiiMasker.MaskEmail(revokedBy));
        }
        return revoked;
    }

    public async Task<int> RevokeUserAsync(string email, string revokedBy, CancellationToken cancellationToken)
    {
        var count = await repository.RevokeByEmailAsync(email.Trim().ToLowerInvariant(), $"revoked by {revokedBy}", Now(), cancellationToken);
        if (count > 0)
        {
            revocations.Notify();
        }
        logger.LogInformation("{Count} session(s) of {Email} revoked by {RevokedBy}", count, PiiMasker.MaskEmail(email), PiiMasker.MaskEmail(revokedBy));
        return count;
    }

    /// <summary>
    /// False once the session is revoked, expired or its user is no longer configured (which revokes it), for connections
    /// that outlive the access token they were opened with (AUTH-028).
    /// </summary>
    public async Task<bool> IsActiveAsync(string sessionId, CancellationToken cancellationToken) =>
        await ActiveSessionAsync(sessionId, Now(), cancellationToken) is not null;

    public Task<List<AuthSession>> ListActiveAsync(CancellationToken cancellationToken) => repository.ListActiveAsync(Now(), cancellationToken);

    private async Task<AuthSession?> ActiveSessionAsync(string sessionId, DateTime now, CancellationToken cancellationToken)
    {
        var session = await repository.GetSessionAsync(sessionId, cancellationToken);
        if (session is null || session.RevokedAt is not null || session.ExpiresAt <= now)
        {
            return null;
        }
        if (settings.Find(session.Email) is null)
        {
            await repository.RevokeAsync(session.Id, "user removed from configuration", now, cancellationToken);
            revocations.Notify();
            logger.LogWarning("Session {SessionId} revoked: {Email} is no longer a configured user", session.Id, PiiMasker.MaskEmail(session.Email));
            return null;
        }
        return session;
    }

    private async Task<IssuedTokens> IssueAsync(string sessionId, bool withRefresh, DateTime now, CancellationToken cancellationToken)
    {
        var access = NewToken();
        var accessExpiresAt = now + settings.AccessTokenLifetime;
        var refresh = withRefresh ? NewToken() : null;
        var refreshExpiresAt = now + settings.RefreshTokenLifetime;
        var tokens = new List<AuthToken>
        {
            new() { Hash = Hash(access), SessionId = sessionId, Kind = AuthTokenKind.Access, CreatedAt = now, ExpiresAt = accessExpiresAt }
        };
        if (refresh is not null)
        {
            tokens.Add(new() { Hash = Hash(refresh), SessionId = sessionId, Kind = AuthTokenKind.Refresh, CreatedAt = now, ExpiresAt = refreshExpiresAt });
        }
        await repository.InsertTokensAsync(tokens, cancellationToken);
        return new IssuedTokens(access, accessExpiresAt, refresh, refreshExpiresAt);
    }

    private DateTime Now() => clock.GetUtcNow().UtcDateTime;

    private static string NewToken() => WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

    internal static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
