using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using SupportHub.Common.Extensions;
using SupportHub.Core.Integrations;
using SupportHub.Integrations.Meta;

namespace SupportHub.Integrations.WhatsApp;

/// <summary>WhatsApp Cloud API (Graph API) calls with the current tenant's number and token.</summary>
public sealed class WhatsAppClient(HttpClient http, IOptions<WhatsAppOptions> options, IOptions<MetaOptions> meta)
{
    /// <summary>Re-engagement required (outside the 24-hour window) and recipient unavailable (CHN-036).</summary>
    private static readonly HashSet<long> PermanentErrorCodes = [131047, 131026];

    /// <returns>The <c>wamid</c> of the sent message.</returns>
    public async Task<string> SendAsync(object body, CancellationToken cancellationToken)
    {
        using var request = Request(HttpMethod.Post, $"{options.Value.PhoneNumberId}/messages");
        request.Content = JsonContent.Create(body);
        using var response = await http.SendAsync(request, cancellationToken);
        using var json = await ReadAsync(response, cancellationToken);
        return json.RootElement.Items("messages").FirstOrDefault().Str("id")
               ?? throw new InvalidOperationException("WhatsApp did not return a message id");
    }

    /// <summary>
    /// IMG-010: looks up the media id for its download URL (valid for about 5 minutes), then downloads it with the same
    /// access token.
    /// </summary>
    public async Task<MediaContent> DownloadMediaAsync(string mediaId, long maxBytes, CancellationToken cancellationToken)
    {
        string url;
        string? mimeType;
        using (var request = Request(HttpMethod.Get, Uri.EscapeDataString(mediaId)))
        using (var response = await http.SendAsync(request, cancellationToken))
        using (var json = await ReadAsync(response, cancellationToken))
        {
            if (json.RootElement.Number("file_size") > maxBytes)
            {
                throw new MediaTooLargeException(maxBytes);
            }
            url = json.RootElement.Str("url") ?? throw new InvalidOperationException($"WhatsApp returned no URL for media {mediaId}");
            mimeType = json.RootElement.Str("mime_type");
        }

        var media = await MediaHttp.GetAsync(http, new Uri(url, UriKind.Absolute), maxBytes, cancellationToken, Authorization());
        return media with { MimeType = mimeType ?? media.MimeType };
    }

    internal async Task<List<ApprovedTemplate>> ListApprovedTemplatesAsync(CancellationToken cancellationToken)
    {
        var templates = new List<ApprovedTemplate>();
        string? url = $"{options.Value.BusinessAccountId}/message_templates?status=APPROVED&fields=name,language,components&limit=100";
        while (url is not null)
        {
            using var request = Request(HttpMethod.Get, url);
            using var response = await http.SendAsync(request, cancellationToken);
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

    /// <param name="url">Relative to the Graph API version root, or absolute (paging links).</param>
    private HttpRequestMessage Request(HttpMethod method, string url) =>
        new(method, new Uri(new Uri($"https://graph.facebook.com/{meta.Value.GraphApiVersion}/"), url)) { Headers = { Authorization = Authorization() } };

    private AuthenticationHeaderValue Authorization() => new("Bearer", options.Value.AccessToken);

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
