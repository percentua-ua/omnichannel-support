namespace SupportHub.Integrations.Telegram;

public enum TelegramMode
{
    /// <summary>getUpdates long polling; no public URL needed (local development).</summary>
    Polling,

    /// <summary>Telegram pushes updates to <see cref="TelegramOptions.WebhookUrl"/>.</summary>
    Webhook
}
