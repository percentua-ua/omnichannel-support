namespace SupportHub.Infrastructure.Channels.WhatsApp;

public sealed class WhatsAppOptions
{
    public const string SectionName = "WhatsApp";

    /// <summary>System user access token of the Meta app.</summary>
    public string AccessToken { get; set; } = "";

    public string PhoneNumberId { get; set; } = "";

    /// <summary>WhatsApp Business Account id, for listing message templates.</summary>
    public string BusinessAccountId { get; set; } = "";

    public bool IsEnabled =>
        !string.IsNullOrWhiteSpace(AccessToken) && !string.IsNullOrWhiteSpace(PhoneNumberId) && !string.IsNullOrWhiteSpace(BusinessAccountId);
}
