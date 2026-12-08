using SupportHub.Common.Enums;

namespace SupportHub.Auth;

/// <summary>What one user may do: their role per tenant (a SuperAdmin is TenantAdmin of every tenant).</summary>
public sealed record UserAccess(string Email, bool IsSuperAdmin, IReadOnlyDictionary<string, TenantRole> Tenants)
{
    public TenantRole? RoleIn(string tenantId) => Tenants.TryGetValue(tenantId, out var role) ? role : null;

    public bool Has(string tenantId, TenantRole minimum) => RoleIn(tenantId) is { } role && role >= minimum;
}
