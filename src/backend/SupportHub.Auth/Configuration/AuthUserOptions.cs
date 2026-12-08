using SupportHub.Common.Enums;

namespace SupportHub.Auth;

public sealed class AuthUserOptions
{
    public string Email { get; set; } = "";
    public Dictionary<string, TenantRole> Tenants { get; set; } = [];
}
