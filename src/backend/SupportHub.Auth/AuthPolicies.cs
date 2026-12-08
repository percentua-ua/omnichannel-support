namespace SupportHub.Auth;

/// <summary>The authorization policies (AUTH-012, AUTH-020, AUTH-022); the tenant policies read the route's <c>{tenantId}</c>.</summary>
public static class AuthPolicies
{
    /// <summary>A signed-in, configured user; the fallback policy of every endpoint not marked otherwise.</summary>
    public const string SignedIn = "SignedIn";

    public const string TenantOperator = "TenantOperator";

    public const string TenantAdmin = "TenantAdmin";

    public const string SuperAdmin = "SuperAdmin";
}
