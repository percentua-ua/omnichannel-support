using System.Text.Json;
using SupportHub.Core.Inbox;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace SupportHub.Integrations.Telegram;

/// <summary>Shared by the webhook endpoint and the long-polling loop.</summary>
public sealed class TelegramUpdateProcessor(InboxIngestService ingest)
{
    /// <returns>The update, or null when <paramref name="json"/> is not a valid update.</returns>
    public static Update? Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<Update>(json, JsonBotAPI.Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public async Task ProcessAsync(Update update, string rawJson, CancellationToken cancellationToken)
    {
        var inbound = TelegramUpdateMapper.Map(update);
        if (inbound is null)
        {
            return;
        }
        await ingest.IngestAsync(inbound, rawJson, cancellationToken);
    }

    public Task ProcessAsync(Update update, CancellationToken cancellationToken) =>
        ProcessAsync(update, JsonSerializer.Serialize(update, JsonBotAPI.Options), cancellationToken);
}
