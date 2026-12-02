using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using SupportHub.Common.Extensions;
using SupportHub.Core.Knowledge;

namespace SupportHub.Integrations.Confluence;

/// <summary>
/// Confluence Cloud REST API v2: lists current pages of the current tenant's spaces and loads page bodies, with that
/// tenant's site and credentials.
/// </summary>
internal sealed class ConfluenceKnowledgeSource(HttpClient http, IOptions<ConfluenceOptions> options) : IKnowledgeSource
{
    private const int PageSize = 250;

    public string Name => "confluence";

    public bool IsEnabled => options.Value.IsEnabled;

    public async IAsyncEnumerable<SourceDocumentRef> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        foreach (var spaceKey in options.Value.SpaceKeys)
        {
            var space = await GetSpaceAsync(spaceKey, cancellationToken);
            string? next = $"wiki/api/v2/spaces/{space.Id}/pages?status=current&limit={PageSize}";

            while (next is not null)
            {
                var page = await GetAsync<PagedResponse<PageSummary>>(next, cancellationToken);
                var webBase = page.Links?.Base ?? $"{options.Value.BaseUrl.TrimEnd('/')}/wiki";
                foreach (var item in page.Results)
                {
                    yield return new SourceDocumentRef(
                        item.Id,
                        (item.Version?.Number ?? 0).ToString(CultureInfo.InvariantCulture),
                        item.Title,
                        item.Links?.WebUi is { } webUi ? webBase + webUi : webBase,
                        spaceKey);
                }
                next = page.Links?.Next?.TrimStart('/');
            }
        }
    }

    public async Task<IReadOnlyList<DocumentSection>> LoadSectionsAsync(SourceDocumentRef document, CancellationToken cancellationToken)
    {
        var page = await GetAsync<PageWithBody>($"wiki/api/v2/pages/{document.Id}?body-format=storage", cancellationToken);
        var storage = page.Body?.Storage?.Value ?? "";
        return storage.Length == 0 ? [] : ConfluenceStorageConverter.ToSections(storage);
    }

    private async Task<Space> GetSpaceAsync(string spaceKey, CancellationToken ct)
    {
        var spaces = await GetAsync<PagedResponse<Space>>($"wiki/api/v2/spaces?keys={Uri.EscapeDataString(spaceKey)}", ct);
        return spaces.Results.FirstOrDefault()
               ?? throw new InvalidOperationException($"Confluence space '{spaceKey}' not found or not accessible");
    }

    private async Task<T> GetAsync<T>(string path, CancellationToken ct)
    {
        var settings = options.Value;
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(new Uri(settings.BaseUrl.WithTrailingSlash()), path));
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{settings.Email}:{settings.ApiToken}")));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            throw new HttpRequestException(
                $"Confluence returned {(int)response.StatusCode} for {path}: {(body.Length > 300 ? body[..300] : body)}", null, response.StatusCode);
        }
        return await response.Content.ReadFromJsonAsync<T>(ct)
               ?? throw new InvalidOperationException($"Confluence returned an empty response for {path}");
    }

    private sealed record PagedResponse<T>(
        [property: JsonPropertyName("results")] List<T> Results,
        [property: JsonPropertyName("_links")] Links? Links);

    private sealed record Links(
        [property: JsonPropertyName("next")] string? Next,
        [property: JsonPropertyName("base")] string? Base,
        [property: JsonPropertyName("webui")] string? WebUi);

    private sealed record Space([property: JsonPropertyName("id")] string Id);

    private sealed record PageSummary(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("title")] string Title,
        [property: JsonPropertyName("version")] PageVersion? Version,
        [property: JsonPropertyName("_links")] Links? Links);

    private sealed record PageVersion([property: JsonPropertyName("number")] int Number);

    private sealed record PageWithBody([property: JsonPropertyName("body")] PageBody? Body);

    private sealed record PageBody([property: JsonPropertyName("storage")] StorageBody? Storage);

    private sealed record StorageBody([property: JsonPropertyName("value")] string? Value);
}
