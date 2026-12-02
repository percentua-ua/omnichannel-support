using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using SupportHub.Common.Extensions;
using SupportHub.Core.Integrations;

namespace SupportHub.Integrations.Viber;

/// <summary>Viber REST Bot API (<c>https://chatapi.viber.com/pa/</c>) with the current tenant's token.</summary>
public sealed class ViberClient(HttpClient http, IOptions<ViberOptions> options)
{
    /// <summary>receiverNotSubscribed (CHN-056).</summary>
    private const long ReceiverNotSubscribed = 6;

    private static readonly string[] WebhookEvents = ["message"];

    /// <returns>The <c>message_token</c> of the sent message.</returns>
    public async Task<string> SendMessageAsync(object body, CancellationToken cancellationToken)
    {
        using var json = await PostAsync("send_message", body, cancellationToken);
        return json.RootElement.Str("message_token") ?? throw new InvalidOperationException("Viber did not return a message token");
    }

    public async Task SetWebhookAsync(string url, CancellationToken cancellationToken)
    {
        using var _ = await PostAsync("set_webhook", new { url, event_types = WebhookEvents, send_name = true }, cancellationToken);
    }

    private async Task<JsonDocument> PostAsync(string path, object body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"https://chatapi.viber.com/pa/{path}") { Content = JsonContent.Create(body) };
        request.Headers.Add("X-Viber-Auth-Token", options.Value.AuthToken);
        using var response = await http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        var status = json.RootElement.Number("status");
        if (status == 0)
        {
            return json;
        }

        using (json)
        {
            var message = $"Viber error {status}: {json.RootElement.Str("status_message")}";
            throw status == ReceiverNotSubscribed ? new PermanentDeliveryException(message) : new InvalidOperationException(message);
        }
    }
}
