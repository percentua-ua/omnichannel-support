using System.Text.Json;
using SupportHub.Common.Enums;
using SupportHub.Common.Extensions;
using SupportHub.Core.Integrations;
using SupportHub.DataLayer.Entities;

namespace SupportHub.Integrations.WhatsApp;

/// <summary>Cloud API webhook → inbound messages (CHN-030..032).</summary>
internal static class WhatsAppWebhookMapper
{
    private static readonly HashSet<string> MediaTypes = ["image", "video", "audio", "document", "sticker"];

    public static List<InboundMessage> Map(JsonElement payload, string phoneNumberId)
    {
        var result = new List<InboundMessage>();
        foreach (var change in payload.Items("entry").SelectMany(e => e.Items("changes")))
        {
            if (change.Str("field") != "messages" || change.Prop("value") is not { } value
                || value.Prop("metadata")?.Str("phone_number_id") != phoneNumberId)
            {
                continue;
            }

            var names = value.Items("contacts")
                .Where(c => c.Str("wa_id") is not null)
                .GroupBy(c => c.Str("wa_id")!)
                .ToDictionary(g => g.Key, g => g.First().Prop("profile")?.Str("name"));

            foreach (var message in value.Items("messages"))
            {
                if (MapMessage(message, names) is { } inbound)
                {
                    result.Add(inbound);
                }
            }
        }
        return result;
    }

    private static InboundMessage? MapMessage(JsonElement message, Dictionary<string, string?> names)
    {
        var type = message.Str("type") ?? "unknown";
        var from = message.Str("from");
        var id = message.Str("id");
        if (type == "reaction" || from is null || id is null)
        {
            return null;
        }

        var text = "";
        List<Attachment> attachments = [];
        if (type == "text")
        {
            text = message.Prop("text")?.Str("body") ?? "";
        }
        else if (MediaTypes.Contains(type))
        {
            var media = message.Prop(type);
            text = media?.Str("caption") ?? "";
            attachments.Add(new Attachment(type, media?.Str("id"), media?.Str("mime_type"), type == "document" ? media?.Str("filename") : null));
        }
        else if (type == "button")
        {
            text = message.Prop("button")?.Str("text") ?? "";
        }
        else if (type == "interactive")
        {
            var interactive = message.Prop("interactive");
            text = interactive?.Prop("button_reply")?.Str("title") ?? interactive?.Prop("list_reply")?.Str("title") ?? "";
        }
        else
        {
            attachments.Add(new Attachment(type, null, null, null));
        }

        var name = names.GetValueOrDefault(from) is { Length: > 0 } profileName ? profileName : $"+{from}";
        var sentAt = DateTimeOffset.FromUnixTimeSeconds(message.Number("timestamp") ?? 0).UtcDateTime;
        return new InboundMessage(ChannelType.WhatsApp, from, id, name, new InboundSender(from, name, null), text, attachments, sentAt);
    }
}
