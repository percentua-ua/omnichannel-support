using MongoDB.Bson.Serialization.Attributes;

namespace SupportHub.DataLayer.Entities;

/// <summary>An issued token, stored only as its SHA-256 hash (hex, the id); deleted by MongoDB after it expires.</summary>
public sealed class AuthToken
{
    [BsonId]
    public string Hash { get; set; } = default!;

    public string SessionId { get; set; } = "";
    public AuthTokenKind Kind { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }

    /// <summary>Refresh tokens: when it was exchanged for a new pair; using it again after the grace is reuse.</summary>
    public DateTime? RotatedAt { get; set; }
}
