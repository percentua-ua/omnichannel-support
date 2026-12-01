using System.Text.Json;
using Microsoft.Extensions.Options;
using SupportHub.Core.Inbox;

namespace SupportHub.Integrations.Instagram;

public sealed class InstagramWebhookProcessor(InboxIngestService ingest, InstagramProfiles profiles, IOptions<InstagramOptions> options)
{
    /// <summary>Ingests every message of the webhook call (CHN-027); throws when storing fails so Meta redelivers.</summary>
    public async Task ProcessAsync(JsonElement payload, string rawJson, CancellationToken cancellationToken)
    {
        foreach (var message in InstagramWebhookMapper.Map(payload, options.Value.AccountId))
        {
            var profile = await profiles.GetAsync(message.Sender.ExternalId, cancellationToken);
            await ingest.IngestAsync(InstagramWebhookMapper.WithProfile(message, profile), rawJson, cancellationToken);
        }
    }
}
