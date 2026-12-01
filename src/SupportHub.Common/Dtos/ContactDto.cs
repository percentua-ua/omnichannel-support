using SupportHub.Common.Enums;

namespace SupportHub.Common.Dtos;

public sealed record ContactDto(
    string Id,
    string DisplayName,
    IReadOnlyList<ContactIdentityDto> Identities,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record ContactIdentityDto(ChannelType Channel, string ExternalId, string? Username);
