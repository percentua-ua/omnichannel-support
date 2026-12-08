namespace SupportHub.Auth;

/// <summary>A new access token, and a new refresh token unless the refresh was inside the rotation grace.</summary>
public sealed record IssuedTokens(string AccessToken, DateTime AccessExpiresAt, string? RefreshToken, DateTime RefreshExpiresAt);
