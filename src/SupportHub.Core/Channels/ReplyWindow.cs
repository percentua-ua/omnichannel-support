using SupportHub.Core.Domain;

namespace SupportHub.Core.Channels;

public enum ReplyWindowState
{
    /// <summary>Free-form replies are allowed.</summary>
    Open,

    /// <summary>WhatsApp after 24 hours: only approved templates can be sent.</summary>
    TemplateOnly,

    /// <summary>Instagram between 24 hours and 7 days: free-form replies need the <c>HUMAN_AGENT</c> tag.</summary>
    HumanAgent,

    /// <summary>Nothing can be sent until the customer writes again.</summary>
    Closed
}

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
