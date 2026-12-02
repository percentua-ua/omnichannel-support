using System.Net.Http.Headers;

namespace SupportHub.Core.Integrations;

/// <summary>Size-limited HTTP downloads for <see cref="IMediaDownloader"/> implementations.</summary>
public static class MediaHttp
{
    /// <summary>
    /// GETs <paramref name="url"/> and reads at most <paramref name="maxBytes"/>. Checks <c>Content-Length</c> first, but
    /// also counts while reading, since the header may be missing or wrong.
    /// </summary>
    /// <param name="authorization">Sent with the request, e.g. the tenant's WhatsApp token; null for public CDN URLs.</param>
    /// <exception cref="MediaTooLargeException">The body is larger than <paramref name="maxBytes"/>.</exception>
    public static async Task<MediaContent> GetAsync(
        HttpClient http, Uri url, long maxBytes, CancellationToken cancellationToken, AuthenticationHeaderValue? authorization = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = authorization;
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > maxBytes)
        {
            throw new MediaTooLargeException(maxBytes);
        }

        await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
        var bytes = await ReadLimitedAsync(body, maxBytes, cancellationToken);
        return new MediaContent(bytes, response.Content.Headers.ContentType?.MediaType);
    }

    /// <exception cref="MediaTooLargeException">The stream is longer than <paramref name="maxBytes"/>.</exception>
    public static async Task<byte[]> ReadLimitedAsync(Stream stream, long maxBytes, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > maxBytes)
            {
                throw new MediaTooLargeException(maxBytes);
            }
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }
}
