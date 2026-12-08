using SupportHub.Common.Enums;

namespace SupportHub.Common.Dtos;

/// <summary>A tenant the user may open and their effective role in it (TenantAdmin for a SuperAdmin).</summary>
public sealed record TenantAccessDto(string Id, TenantRole Role);
