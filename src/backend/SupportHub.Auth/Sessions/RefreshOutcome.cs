namespace SupportHub.Auth;

public enum RefreshOutcome
{
    /// <summary>A new access token and a new refresh token; the presented refresh token is used up.</summary>
    Rotated,

    /// <summary>The refresh token was rotated a moment ago (another tab): a new access token only (AUTH-007).</summary>
    AccessOnly,

    /// <summary>Unknown, expired or revoked token, or the user is no longer configured.</summary>
    Invalid,

    /// <summary>A refresh token used after its rotation grace: the whole session is revoked (AUTH-006).</summary>
    Reused
}
