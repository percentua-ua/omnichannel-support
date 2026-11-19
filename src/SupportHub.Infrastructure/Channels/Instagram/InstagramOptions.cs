namespace SupportHub.Infrastructure.Channels.Instagram;

public sealed class InstagramOptions
{
    public const string SectionName = "Instagram";

    /// <summary>
    /// System-user token from Unified login (or a Facebook-login token), or a long-lived Instagram-login token
    /// with <c>GraphHost = graph.instagram.com</c>.
    /// </summary>
    public string AccessToken { get; set; } = "";

    /// <summary>Instagram professional account id (the webhook's <c>entry.id</c>).</summary>
    public string AccountId { get; set; } = "";

    /// <summary>
    /// Graph API host (CHN-028): <c>graph.facebook.com</c> for Unified-login / Facebook-login tokens,
    /// <c>graph.instagram.com</c> for Instagram-login tokens.
    /// </summary>
    public string GraphHost { get; set; } = DefaultGraphHost;

    public const string DefaultGraphHost = "graph.facebook.com";

    /// <summary>The configured host, or the default when the setting is blank.</summary>
    public string ResolvedGraphHost => string.IsNullOrWhiteSpace(GraphHost) ? DefaultGraphHost : GraphHost.Trim();

    public bool IsEnabled => !string.IsNullOrWhiteSpace(AccessToken) && !string.IsNullOrWhiteSpace(AccountId);
}
