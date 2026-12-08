namespace SupportHub.Auth;

public sealed record RefreshResult(RefreshOutcome Outcome, IssuedTokens? Tokens);
