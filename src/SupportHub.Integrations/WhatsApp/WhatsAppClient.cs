using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using SupportHub.Common.Extensions;
using SupportHub.Core.Integrations;

namespace SupportHub.Integrations.WhatsApp;

/// <summary>WhatsApp Cloud API (Graph API) calls.</summary>
public sealed class WhatsAppClient(HttpClient http, IOptions<WhatsAppOptions> options)
{
    /// <summary>Re-engagement required (outside the 24-hour window) and recipient unavailable (CHN-036).</summary>
    private static readonly HashSet<long> PermanentErrorCodes = [131047, 131026];

    /// <returns>The <c>wamid</c> of the sent message.</returns>
    public async Task<string> SendAsync(object body, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync($"{options.Value.PhoneNumberId}/messages", body, cancellationToken);
        using var json = await ReadAsync(response, cancellationToken);
        return json.RootElement.Items("messages").FirstOrDefault().Str("id")
               ?? throw new InvalidOperationException("WhatsApp did not return a message id");
    }

    internal async Task<List<ApprovedTemplate>> ListApprovedTemplatesAsync(CancellationToken cancellationToken)
    {
        var templates = new List<ApprovedTemplate>();
        string? url = $"{options.Value.BusinessAccountId}/message_templates?status=APPROVED&fields=name,language,components&limit=100";
        while (url is not null)
        {
            using var response = await http.GetAsync(new Uri(url, UriKind.RelativeOrAbsolute), cancellationToken);
            using var json = await ReadAsync(response, cancellationToken);
            foreach (var item in json.RootElement.Items("data"))
            {
                var body = item.Items("components").FirstOrDefault(c => c.Str("type") == "BODY").Str("text") ?? "";
                templates.Add(new ApprovedTemplate(item.Str("name") ?? "", item.Str("language") ?? "", body));
            }
            url = json.RootElement.Prop("paging")?.Str("next");
        }
        return templates;
    }

    private static async Task<JsonDocument> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        JsonDocument json;
        try
        {
            json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            throw new HttpRequestException($"WhatsApp returned {(int)response.StatusCode} without a JSON body", null, response.StatusCode);
        }
        if (response.IsSuccessStatusCode)
        {
            return json;
        }

        using (json)
        {
            var error = json.RootElement.Prop("error");
            var code = error?.Number("code");
            var message = $"WhatsApp error {code}: {error?.Str("message") ?? response.ReasonPhrase}";
            if (code is { } c && PermanentErrorCodes.Contains(c))
            {
                throw new PermanentDeliveryException(message);
            }
            throw new HttpRequestException(message, null, response.StatusCode);
        }
    }
}
