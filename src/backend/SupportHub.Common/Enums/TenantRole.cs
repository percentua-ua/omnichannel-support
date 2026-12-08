namespace SupportHub.Common.Enums;

/// <summary>A user's role in one tenant (AUTH-012); a higher value includes everything a lower one may do.</summary>
public enum TenantRole
{
    Operator = 1,
    TenantAdmin = 2
}
