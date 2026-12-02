using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using SupportHub.Common.Extensions;
using SupportHub.Core.Integrations;
using SupportHub.Integrations.Meta;

namespace SupportHub.Integrations.Instagram;

public sealed record InstagramProfile(string? Name, string? Username);

/// <summary>Instagram messaging over the Graph API (host from <c>Instagram:GraphHost</c>), as the current tenant.</summary>
public sealed class InstagramClient(HttpClient http, IOptions<InstagramOptions> options, IOptions<MetaOptions> meta)
{
    /// <returns>The <c>message_id</c> of the sent message.</returns>
    public async Task<string> SendAsync(object body, CancellationToken cancellationToken)
    {
        using var request = Request(HttpMethod.Post, $"{options.Value.AccountId}/messages");
        request.Content = JsonContent.Create(body);
        using var response = await http.SendAsync(request, cancellationToken);
        using var json = await ReadAsync(response, cancellationToken);
        return json.RootElement.Str("message_id") ?? throw new InvalidOperationException("Instagram did not return a message id");
    }

    public async Task<InstagramProfile> GetProfileAsync(string igsid, CancellationToken cancellationToken)
    {
        using var request = Request(HttpMethod.Get, $"{Uri.EscapeDataString(igsid)}?fields=name,username");
        using var response = await http.SendAsync(request, cancellationToken);
        using var json = await ReadAsync(response, cancellationToken);
        return new InstagramProfile(json.RootElement.Str("name"), json.RootElement.Str("username"));
    }

    private HttpRequestMessage Request(HttpMethod method, string path)
    {
        var settings = options.Value;
        return new HttpRequestMessage(method, $"https://{settings.ResolvedGraphHost}/{meta.Value.GraphApiVersion}/{path}")
        {
            Headers = { Authorization = new AuthenticationHeaderValue("Bearer", settings.AccessToken) }
        };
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
            throw new HttpRequestException($"Instagram returned {(int)response.StatusCode} without a JSON body", null, response.StatusCode);
        }
        if (response.IsSuccessStatusCode)
        {
            return json;
        }

        using (json)
        {
            var error = json.RootElement.Prop("error");
            var message = $"Instagram error {error?.Number("code")}: {error?.Str("message") ?? response.ReasonPhrase}";
            if (IsPermanent(error?.Number("code"), error?.Number("error_subcode")))
            {
                throw new PermanentDeliveryException(message);
            }
            throw new HttpRequestException(message, null, response.StatusCode);
        }
    }

    /// <summary>
    /// CHN-045: code 10 / subcode 2018278 = sent outside the allowed window; code 551 = the person isn't available;
    /// subcode 2534022 = outside the human agent window.
    /// </summary>
    internal static bool IsPermanent(long? code, long? subcode) =>
        code == 551 || subcode is 2018278 or 2534022;
}
