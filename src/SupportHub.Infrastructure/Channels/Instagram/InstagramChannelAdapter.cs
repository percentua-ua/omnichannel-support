using SupportHub.Core.Channels;
using SupportHub.Core.Domain;
using SupportHub.Core.Text;

namespace SupportHub.Infrastructure.Channels.Instagram;

internal sealed class InstagramChannelAdapter(InstagramClient client, TimeProvider clock) : IChannelAdapter
{
    internal const int MaxMessageLength = 1000;

    public ChannelType Channel => ChannelType.Instagram;

    public async Task<SendResult> SendAsync(OutboundMessage message, CancellationToken cancellationToken)
    {
        string? lastId = null;
        foreach (var body in Requests(message))
        {
            lastId = await client.SendAsync(body, cancellationToken);
        }
        return new SendResult(lastId!, clock.GetUtcNow().UtcDateTime);
    }

    /// <summary>CHN-044: split at 1000 characters; the human agent tag between 24 hours and 7 days.</summary>
    internal static IEnumerable<object> Requests(OutboundMessage message)
    {
        var recipient = new { id = message.ExternalChatId };
        foreach (var part in MessageSplitter.Split(message.Text, MaxMessageLength))
        {
            yield return message.Window == ReplyWindowState.HumanAgent
                ? new { recipient, message = new { text = part }, messaging_type = "MESSAGE_TAG", tag = "HUMAN_AGENT" }
                : new { recipient, message = new { text = part } };
        }
    }
}
