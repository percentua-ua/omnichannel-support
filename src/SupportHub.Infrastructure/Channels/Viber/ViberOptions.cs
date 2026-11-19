namespace SupportHub.Infrastructure.Channels.Viber;

public sealed class ViberOptions
{
    public const string SectionName = "Viber";

    /// <summary>Bot auth token; also the key of the webhook signature.</summary>
    public string AuthToken { get; set; } = "";

    /// <summary>Shown as the sender of replies (max 28 characters).</summary>
    public string SenderName { get; set; } = "Support";

    /// <summary>Public HTTPS URL ending in <c>/webhooks/viber</c>.</summary>
    public string WebhookUrl { get; set; } = "";

    public bool IsEnabled => !string.IsNullOrWhiteSpace(AuthToken);
}
