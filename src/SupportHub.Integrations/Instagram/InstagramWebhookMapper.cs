using System.Text.Json;
using SupportHub.Common.Enums;
using SupportHub.Common.Extensions;
using SupportHub.Core.Integrations;
using SupportHub.DataLayer.Entities;

namespace SupportHub.Integrations.Instagram;

/// <summary>Instagram messaging webhook → inbound messages (CHN-040, CHN-041, CHN-043). Sender names are added later (CHN-042).</summary>
internal static class InstagramWebhookMapper
{
    public static List<InboundMessage> Map(JsonElement payload, string accountId)
    {
        var result = new List<InboundMessage>();
        if (payload.Str("object") != "instagram")
        {
            return result;
        }

        foreach (var entry in payload.Items("entry").Where(e => e.Str("id") == accountId))
        {
            foreach (var evt in entry.Items("messaging"))
            {
                if (MapEvent(evt, accountId) is { } inbound)
                {
                    result.Add(inbound);
                }
            }
        }
        return result;
    }

    private static InboundMessage? MapEvent(JsonElement evt, string accountId)
    {
        var sender = evt.Prop("sender")?.Str("id");
        if (sender is null || sender == accountId || evt.Prop("recipient")?.Str("id") != accountId)
        {
            return null;
        }

        string? mid;
        string text;
        List<Attachment> attachments = [];
        if (evt.Prop("message") is { } message)
        {
            if (message.Flag("is_echo") || message.Flag("is_deleted"))
            {
                return null;
            }
            mid = message.Str("mid");
            text = message.Str("text") ?? "";
            attachments.AddRange(message.Items("attachments").Select(a =>
                new Attachment(a.Str("type") ?? "unknown", a.Prop("payload")?.Str("url"), null, null)));
        }
        else if (evt.Prop("postback") is { } postback)
        {
            mid = postback.Str("mid");
            text = postback.Str("title") ?? "";
        }
        else
        {
            return null;
        }

        if (mid is null)
        {
            return null;
        }
        var sentAt = DateTimeOffset.FromUnixTimeMilliseconds(evt.Number("timestamp") ?? 0).UtcDateTime;
        return new InboundMessage(ChannelType.Instagram, sender, mid, sender, new InboundSender(sender, sender, null), text, attachments, sentAt);
    }

    /// <summary>CHN-042: name, else @username, else the IGSID.</summary>
    public static InboundMessage WithProfile(InboundMessage message, InstagramProfile? profile)
    {
        if (profile is null)
        {
            return message;
        }
        var name = !string.IsNullOrWhiteSpace(profile.Name) ? profile.Name
            : !string.IsNullOrWhiteSpace(profile.Username) ? $"@{profile.Username}"
            : message.Sender.ExternalId;
        return message with { ChatTitle = name, Sender = message.Sender with { DisplayName = name, Username = profile.Username } };
    }
}
