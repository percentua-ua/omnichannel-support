namespace SupportHub.Core.Ai;

public sealed class AnthropicOptions
{
    public const string SectionName = "Anthropic";

    public string ApiKey { get; set; } = "";
    public string BaseUrl { get; set; } = "https://api.anthropic.com/";
    public string ApiVersion { get; set; } = "2023-06-01";

    /// <summary>Writes the customer-facing draft.</summary>
    public string Model { get; set; } = "claude-sonnet-5-5";

    /// <summary>Cheap model for rewriting the conversation into a search query.</summary>
    public string FastModel { get; set; } = "claude-haiku-5-5";

    /// <summary>
    /// <c>output_config.effort</c> for <see cref="FastModel"/>. Claude Haiku 5.5 thinks by default (effort
    /// <c>medium</c>); <c>low</c> keeps the query rewrite fast and cheap. Set it empty for models without effort
    /// support, such as <c>claude-haiku-4-5</c>.
    /// </summary>
    public string FastModelEffort { get; set; } = "low";

    /// <summary>Describes images (IMG-013). Empty means <see cref="FastModel"/>.</summary>
    public string VisionModel { get; set; } = "";

    /// <summary><c>output_config.effort</c> for <see cref="VisionModel"/>. Null means <see cref="FastModelEffort"/>; empty sends none.</summary>
    public string? VisionModelEffort { get; set; }

    public string ResolvedVisionModel => string.IsNullOrWhiteSpace(VisionModel) ? FastModel : VisionModel;

    public string ResolvedVisionModelEffort => VisionModelEffort ?? FastModelEffort;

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
