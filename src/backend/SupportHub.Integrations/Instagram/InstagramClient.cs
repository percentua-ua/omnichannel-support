using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using SupportHub.Common.Extensions;
using SupportHub.Core.Integrations;

namespace SupportHub.Integrations.Instagram;

public sealed record InstagramProfile(string? Name, string? Username);

/// <summary>Instagram messaging over the Graph API (host from <c>Instagram:GraphHost</c>).</summary>
public sealed class InstagramClient(HttpClient http, IOptions<InstagramOptions> options)
{
    /// <returns>The <c>message_id</c> of the sent message.</returns>
    public async Task<string> SendAsync(object body, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync($"{options.Value.AccountId}/messages", body, cancellationToken);
        using var json = await ReadAsync(response, cancellationToken);
        return json.RootElement.Str("message_id") ?? throw new InvalidOperationException("Instagram did not return a message id");
    }

    public async Task<InstagramProfile> GetProfileAsync(string igsid, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(new Uri($"{Uri.EscapeDataString(igsid)}?fields=name,username", UriKind.Relative), cancellationToken);
        using var json = await ReadAsync(response, cancellationToken);
        return new InstagramProfile(json.RootElement.Str("name"), json.RootElement.Str("username"));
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
