namespace SupportHub.Integrations;

/// <summary>
/// Telegram and Viber deliver to the URL we register. A URL of another tenant would put this tenant's messages into that
/// tenant's inbox, so it must end with <c>/webhooks/{tenantId}/{channel}</c>.
/// </summary>
internal static class TenantWebhookUrl
{
    public static string PathFor(string tenantId, string channel) => $"/webhooks/{tenantId}/{channel}";

    public static bool IsFor(string? url, string tenantId, string channel) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && uri.AbsolutePath.TrimEnd('/').EndsWith(PathFor(tenantId, channel), StringComparison.Ordinal);
}
