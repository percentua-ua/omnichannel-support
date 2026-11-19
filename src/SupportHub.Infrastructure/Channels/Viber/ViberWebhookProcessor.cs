using System.Text.Json;
using MongoDB.Bson;
using SupportHub.Infrastructure.Inbox;

namespace SupportHub.Infrastructure.Channels.Viber;

public sealed class ViberWebhookProcessor(InboxIngestService ingest)
{
    /// <summary>Ingests <c>message</c> events and ignores the rest (CHN-051); throws when storing fails so Viber redelivers.</summary>
    public async Task ProcessAsync(JsonElement callback, string rawJson, CancellationToken cancellationToken)
    {
        if (ViberEventMapper.Map(callback) is { } message)
        {
            await ingest.IngestAsync(message, BsonDocument.Parse(rawJson), cancellationToken);
        }
    }
}
