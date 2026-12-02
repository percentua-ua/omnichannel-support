namespace SupportHub.Integrations.Telegram;

/// <summary>
/// Telegram bot. Updates arrive only by webhook, so <see cref="WebhookUrl"/> must be reachable from Telegram's servers
/// (locally through a tunnel, see the README).
/// </summary>
public sealed class TelegramOptions
{
    public const string SectionName = "Telegram";

    public string BotToken { get; set; } = "";

    /// <summary>Public HTTPS URL of <c>/webhooks/telegram</c>, e.g. <c>https://support.example.com/webhooks/telegram</c>.</summary>
    public string WebhookUrl { get; set; } = "";

    /// <summary>Sent by Telegram in <c>X-Telegram-Bot-Api-Secret-Token</c>; 1-256 chars of A-Z, a-z, 0-9, _ and -.</summary>
    public string WebhookSecret { get; set; } = "";

    public bool IsEnabled => !string.IsNullOrWhiteSpace(BotToken);
}
