namespace SupportHub.Infrastructure.Channels.Telegram;

public enum TelegramMode
{
    /// <summary>getUpdates long polling; no public URL needed (local development).</summary>
    Polling,

    /// <summary>Telegram pushes updates to <see cref="TelegramOptions.WebhookUrl"/>.</summary>
    Webhook
}

public sealed class TelegramOptions
{
    public const string SectionName = "Telegram";

    public string BotToken { get; set; } = "";
    public TelegramMode Mode { get; set; } = TelegramMode.Polling;

    /// <summary>Public HTTPS URL of <c>/webhooks/telegram</c>, e.g. <c>https://support.example.com/webhooks/telegram</c>.</summary>
    public string WebhookUrl { get; set; } = "";

    /// <summary>Sent by Telegram in <c>X-Telegram-Bot-Api-Secret-Token</c>; 1-256 chars of A-Z, a-z, 0-9, _ and -.</summary>
    public string WebhookSecret { get; set; } = "";

    public bool IsEnabled => !string.IsNullOrWhiteSpace(BotToken);
}
