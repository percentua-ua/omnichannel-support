using System.Security.Cryptography;
using System.Text;

namespace SupportHub.Integrations.Telegram;

/// <summary>
/// Telegram bot. Updates arrive only by webhook, so <see cref="WebhookUrl"/> must be reachable from Telegram's servers
/// (locally through a tunnel, see the README).
/// </summary>
public sealed class TelegramOptions
{
    public const string SectionName = "Telegram";

    public string BotToken { get; set; } = "";

    /// <summary>
    /// Public HTTPS URL of the tenant's webhook, ending in <c>/webhooks/{tenantId}/telegram</c>, e.g.
    /// <c>https://support.example.com/webhooks/bags/telegram</c>.
    /// </summary>
    public string WebhookUrl { get; set; } = "";

    public bool IsEnabled => !string.IsNullOrWhiteSpace(BotToken);

    // Not a setting (CHN-015): the lowercase hex SHA-256 of the bot token, 64 characters, a valid secret_token; empty
    // without a bot. Registered with setWebhook and compared with X-Telegram-Bot-Api-Secret-Token.
    public string WebhookSecret =>
        IsEnabled ? Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(BotToken))) : "";
}
