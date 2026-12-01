using SupportHub.Common.Enums;

namespace SupportHub.Core.Inbox;

/// <param name="EndsAt">When the current state ends; null when it never does.</param>
public sealed record ReplyWindow(ReplyWindowState State, DateTime? EndsAt)
{
    public static readonly TimeSpan StandardWindow = TimeSpan.FromHours(24);
    public static readonly TimeSpan HumanAgentWindow = TimeSpan.FromDays(7);

    public bool AllowsFreeForm => State is ReplyWindowState.Open or ReplyWindowState.HumanAgent;

    /// <summary>CHN-060</summary>
    public static ReplyWindow For(ChannelType channel, DateTime? lastInboundAt, DateTime now)
    {
        var since = lastInboundAt is null ? (TimeSpan?)null : now - lastInboundAt.Value;
        return channel switch
        {
            ChannelType.WhatsApp when since <= StandardWindow => new(ReplyWindowState.Open, lastInboundAt + StandardWindow),
            ChannelType.WhatsApp => new(ReplyWindowState.TemplateOnly, null),
            ChannelType.Instagram when since <= StandardWindow => new(ReplyWindowState.Open, lastInboundAt + StandardWindow),
            ChannelType.Instagram when since <= HumanAgentWindow => new(ReplyWindowState.HumanAgent, lastInboundAt + HumanAgentWindow),
            ChannelType.Instagram => new(ReplyWindowState.Closed, null),
            _ => new(ReplyWindowState.Open, null)
        };
    }
}
