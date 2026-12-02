using Microsoft.Extensions.Options;
using SupportHub.Common.Enums;
using SupportHub.Common.Helpers;
using SupportHub.Core.Integrations;

namespace SupportHub.Integrations.Viber;

internal sealed class ViberChannelAdapter(ViberClient client, IOptions<ViberOptions> options, TimeProvider clock) : IChannelAdapter
{
    internal const int MaxMessageLength = 7000;

    public ChannelType Channel => ChannelType.Viber;

    public bool IsEnabled => options.Value.IsEnabled;

    public async Task<SendResult> SendAsync(OutboundMessage message, CancellationToken cancellationToken)
    {
        string? lastToken = null;
        foreach (var body in Requests(message, options.Value.SenderName))
        {
            lastToken = await client.SendMessageAsync(body, cancellationToken);
        }
        return new SendResult(lastToken!, clock.GetUtcNow().UtcDateTime);
    }

    /// <summary>CHN-055</summary>
    internal static IEnumerable<object> Requests(OutboundMessage message, string senderName) =>
        MessageSplitter.Split(message.Text, MaxMessageLength)
            .Select(part => new { receiver = message.ExternalChatId, type = "text", text = part, sender = new { name = senderName } });
}
