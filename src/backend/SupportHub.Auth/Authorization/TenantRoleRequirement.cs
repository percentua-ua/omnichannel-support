using Microsoft.AspNetCore.Authorization;
using SupportHub.Common.Enums;

namespace SupportHub.Auth;

/// <summary>At least <see cref="MinimumRole"/> in the tenant of the route's <c>{tenantId}</c>.</summary>
public sealed record TenantRoleRequirement(TenantRole MinimumRole) : IAuthorizationRequirement;
