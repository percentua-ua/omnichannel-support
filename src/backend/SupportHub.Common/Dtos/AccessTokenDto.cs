namespace SupportHub.Common.Dtos;

/// <summary>A short-lived access token for <c>Authorization: Bearer</c>; the UI keeps it in memory only (AUTH-005).</summary>
public sealed record AccessTokenDto(string AccessToken, DateTime ExpiresAt);
