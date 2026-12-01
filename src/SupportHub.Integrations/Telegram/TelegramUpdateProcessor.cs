using System.Text.Json;
using SupportHub.Core.Inbox;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace SupportHub.Integrations.Telegram;

/// <summary>Stores the message of an update posted to the Telegram webhook.</summary>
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
}
