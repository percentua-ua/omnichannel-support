namespace SupportHub.Common.Dtos;

/// <summary>The signed-in user (AUTH-024).</summary>
public sealed record MeDto(string Email, string Name, bool IsSuperAdmin, IReadOnlyList<TenantAccessDto> Tenants);
