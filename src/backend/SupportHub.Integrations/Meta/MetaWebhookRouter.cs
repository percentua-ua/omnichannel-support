using System.Text.Json;
using System.Text.Json.Nodes;
using SupportHub.Common.Extensions;

namespace SupportHub.Integrations.Meta;

/// <summary>One recipient's share of a Meta webhook, shaped like the original payload (<c>{ object, entry: [...] }</c>).</summary>
public sealed record MetaWebhookPart(string RecipientId, string Json);

/// <summary>
/// One Meta app serves every tenant, so a webhook call may carry entries for several tenants. Splits it by
/// recipient before anything is stored: Instagram by <c>entry[].id</c>, WhatsApp by each change's
/// <c>value.metadata.phone_number_id</c> (re-wrapped in its entry).
/// </summary>
public static class MetaWebhookRouter
{
    public static IReadOnlyList<MetaWebhookPart> SplitInstagram(JsonElement payload) =>
        Group(payload, payload.Items("entry").Select(entry => (entry.Str("id") ?? "", JsonNode.Parse(entry.GetRawText()))));

    public static IReadOnlyList<MetaWebhookPart> SplitWhatsApp(JsonElement payload) =>
        Group(payload, payload.Items("entry").SelectMany(entry => entry.Items("changes").Select(change => (
            change.Prop("value")?.Prop("metadata")?.Str("phone_number_id") ?? "",
            (JsonNode?)new JsonObject { ["id"] = entry.Str("id"), ["changes"] = new JsonArray(JsonNode.Parse(change.GetRawText())) }))));

    /// <summary>A recipient id for the logs, all but its last 4 characters masked.</summary>
    public static string Mask(string id) => id.Length <= 4 ? new string('*', id.Length) : new string('*', id.Length - 4) + id[^4..];

    private static List<MetaWebhookPart> Group(JsonElement payload, IEnumerable<(string Recipient, JsonNode? Entry)> entries) =>
        entries.GroupBy(e => e.Recipient, StringComparer.Ordinal)
            .Select(group => new MetaWebhookPart(group.Key, new JsonObject
            {
                ["object"] = payload.Str("object"),
                ["entry"] = new JsonArray([.. group.Select(e => e.Entry)])
            }.ToJsonString()))
            .ToList();
}
