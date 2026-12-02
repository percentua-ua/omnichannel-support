namespace SupportHub.Integrations.Confluence;

public sealed class ConfluenceOptions
{
    public const string SectionName = "Confluence";

    /// <summary>
    /// API root ending with a slash: the site, e.g. <c>https://your-company.atlassian.net/</c>, for a classic API token, or
    /// <c>https://api.atlassian.com/ex/confluence/{cloudId}/</c> for a scoped one. Paths are resolved relative to it.
    /// </summary>
    public string BaseUrl { get; set; } = "";

    public string Email { get; set; } = "";
    public string ApiToken { get; set; } = "";

    /// <summary>Only these spaces are indexed. Keep restricted spaces out of this list.</summary>
    public string[] SpaceKeys { get; set; } = [];

    public bool IsEnabled =>
        !string.IsNullOrWhiteSpace(BaseUrl)
        && !string.IsNullOrWhiteSpace(Email)
        && !string.IsNullOrWhiteSpace(ApiToken)
        && SpaceKeys.Length > 0;
}
