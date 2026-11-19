namespace SupportHub.Infrastructure.Knowledge.Confluence;

public sealed class ConfluenceOptions
{
    public const string SectionName = "Confluence";

    /// <summary>Site root, e.g. <c>https://your-company.atlassian.net</c>.</summary>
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
