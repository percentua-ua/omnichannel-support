using System.Text.Json;

namespace SupportHub.Api.Controllers;

/// <summary>Webhook bodies are read raw, because signatures are computed over the exact bytes.</summary>
internal static class WebhookBody
{
    public static async Task<byte[]> ReadAsync(HttpRequest request, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        await request.Body.CopyToAsync(buffer, ct);
        return buffer.ToArray();
    }

    /// <returns>Null unless <paramref name="body"/> is a JSON object.</returns>
    public static JsonDocument? ParseObject(byte[] body)
    {
        try
        {
            var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                return document;
            }
            document.Dispose();
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
