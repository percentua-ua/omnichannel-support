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

    /// <summary>
    /// USD per million tokens by model id, used only to estimate spend in logs and dashboards. A model without an
    /// entry is logged with an estimated cost of 0.
    /// </summary>
    public Dictionary<string, ModelPrice> Prices { get; set; } = [];

    public bool IsEnabled => !string.IsNullOrWhiteSpace(ApiKey);
}

/// <summary>List prices in USD per million tokens.</summary>
public sealed class ModelPrice
{
    public decimal Input { get; set; }
    public decimal Output { get; set; }
    public decimal CacheRead { get; set; }
    public decimal CacheWrite { get; set; }
}
