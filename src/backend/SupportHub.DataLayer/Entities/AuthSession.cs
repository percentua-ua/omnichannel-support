using MongoDB.Bson.Serialization.Attributes;

namespace SupportHub.DataLayer.Entities;

/// <summary>One sign-in of one user (a token family, AUTH-004): its access and refresh tokens live in <see cref="AuthToken"/>.</summary>
public sealed class AuthSession
{
    [BsonId]
    public string Id { get; set; } = default!;

    public string Email { get; set; } = "";
    public string Name { get; set; } = "";
    public string UserAgent { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public DateTime LastUsedAt { get; set; }

    /// <summary>When the current refresh token expires; MongoDB deletes the session after it (TTL index).</summary>
    public DateTime ExpiresAt { get; set; }

    public DateTime? RevokedAt { get; set; }
    public string? RevokedReason { get; set; }
}
