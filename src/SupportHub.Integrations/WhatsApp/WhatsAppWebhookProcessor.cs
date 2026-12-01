using System.Text.Json;
using Microsoft.Extensions.Options;
using SupportHub.Core.Inbox;

namespace SupportHub.Integrations.WhatsApp;

public sealed class WhatsAppWebhookProcessor(InboxIngestService ingest, IOptions<WhatsAppOptions> options)
{
    /// <summary>Ingests every message of the webhook call (CHN-027); throws when storing fails so Meta redelivers.</summary>
    public async Task ProcessAsync(JsonElement payload, string rawJson, CancellationToken cancellationToken)
    {
        var messages = WhatsAppWebhookMapper.Map(payload, options.Value.PhoneNumberId);
        foreach (var message in messages)
        {
            await ingest.IngestAsync(message, rawJson, cancellationToken);
        }
    }
}
