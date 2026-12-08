namespace SupportHub.Common.Dtos;

/// <summary>An active sign-in session, for SuperAdmins (AUTH-027).</summary>
public sealed record SessionDto(string Id, string Email, string Name, DateTime CreatedAt, DateTime LastUsedAt, DateTime ExpiresAt, string UserAgent);
