using SupportHub.Common.Enums;

namespace SupportHub.DataLayer.Entities;

public sealed class Contact
{
    public string Id { get; set; } = default!;
    public string DisplayName { get; set; } = "";
    public List<ContactIdentity> Identities { get; set; } = [];
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed record ContactIdentity(ChannelType Channel, string ExternalId, string? Username);
