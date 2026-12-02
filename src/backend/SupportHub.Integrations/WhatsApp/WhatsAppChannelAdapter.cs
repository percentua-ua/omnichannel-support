using Microsoft.Extensions.Options;
using SupportHub.Common.Enums;
using SupportHub.Common.Helpers;
using SupportHub.Core.Integrations;

namespace SupportHub.Integrations.WhatsApp;

internal sealed class WhatsAppChannelAdapter(WhatsAppClient client, IOptions<WhatsAppOptions> options, TimeProvider clock) : IChannelAdapter
{
    internal const int MaxMessageLength = 4096;

    public ChannelType Channel => ChannelType.WhatsApp;

    public bool IsEnabled => options.Value.IsEnabled;

    public async Task<SendResult> SendAsync(OutboundMessage message, CancellationToken cancellationToken)
    {
        string? lastId = null;
        foreach (var body in Requests(message))
        {
            lastId = await client.SendAsync(body, cancellationToken);
        }
        return new SendResult(lastId!, clock.GetUtcNow().UtcDateTime);
    }

    /// <summary>CHN-033 (text, split) and CHN-035 (template).</summary>
    internal static IEnumerable<object> Requests(OutboundMessage message)
    {
        if (message.Template is { } template)
        {
            object[] components = template.Parameters.Count == 0
                ? []
                : [new { type = "body", parameters = template.Parameters.Select(p => new { type = "text", text = p }).ToArray() }];
            yield return new
            {
                messaging_product = "whatsapp",
                to = message.ExternalChatId,
                type = "template",
                template = new { name = template.Name, language = new { code = template.Language }, components }
            };
            yield break;
        }

        foreach (var part in MessageSplitter.Split(message.Text, MaxMessageLength))
        {
            yield return new
            {
                messaging_product = "whatsapp",
                recipient_type = "individual",
                to = message.ExternalChatId,
                type = "text",
                text = new { body = part, preview_url = false }
            };
        }
    }
}
