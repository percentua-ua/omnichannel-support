namespace SupportHub.Infrastructure.Ai;

public sealed class AnthropicOptions
{
    public const string SectionName = "Anthropic";

    public string ApiKey { get; set; } = "";
    public string BaseUrl { get; set; } = "https://api.anthropic.com/";
    public string ApiVersion { get; set; } = "2023-06-01";

    /// <summary>Writes the customer-facing draft.</summary>
    public string Model { get; set; } = "claude-sonnet-5-5";

    /// <summary>Cheap model for rewriting the conversation into a search query.</summary>
    public string FastModel { get; set; } = "claude-haiku-4-5";

    /// <summary>Includes the model's thinking tokens (ADR 0007).</summary>
    public int MaxTokens { get; set; } = 8000;

    public bool IsEnabled => !string.IsNullOrWhiteSpace(ApiKey);
}
