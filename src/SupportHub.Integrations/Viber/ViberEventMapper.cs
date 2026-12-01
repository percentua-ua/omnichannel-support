using System.Text.Json;
using SupportHub.Common.Enums;
using SupportHub.Common.Extensions;
using SupportHub.Core.Integrations;
using SupportHub.DataLayer.Entities;

namespace SupportHub.Integrations.Viber;

/// <summary>Viber callback → inbound message (CHN-051..053).</summary>
internal static class ViberEventMapper
{
    public const string FallbackName = "Viber user";
    private static readonly HashSet<string> FileTypes = ["picture", "video", "file"];

    /// <returns>The message for a <c>message</c> event; null for every other event.</returns>
    public static InboundMessage? Map(JsonElement callback)
    {
        if (callback.Str("event") != "message"
            || callback.Prop("sender") is not { } sender || sender.Str("id") is not { } senderId
            || callback.Str("message_token") is not { } token
            || callback.Prop("message") is not { } message)
        {
            return null;
        }

        var type = message.Str("type") ?? "unknown";
        var text = "";
        List<Attachment> attachments = [];
        if (type == "text")
        {
            text = message.Str("text") ?? "";
        }
        else if (FileTypes.Contains(type))
        {
            text = message.Str("text") ?? "";
            attachments.Add(new Attachment(type, message.Str("media"), null, message.Str("file_name")));
        }
        else if (type == "sticker")
        {
            attachments.Add(new Attachment("sticker", message.Str("sticker_id"), null, null));
        }
        else if (type == "url")
        {
            text = message.Str("media") ?? "";
        }
        else
        {
            attachments.Add(new Attachment(type, null, null, null));
        }

        var name = sender.Str("name") is { Length: > 0 } n ? n : FallbackName;
        var sentAt = DateTimeOffset.FromUnixTimeMilliseconds(callback.Number("timestamp") ?? 0).UtcDateTime;
        return new InboundMessage(ChannelType.Viber, senderId, token, name, new InboundSender(senderId, name, null), text, attachments, sentAt);
    }
}
