using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SupportHub.Common.Extensions;
using SupportHub.Common.Observability;
using SupportHub.DataLayer.Entities;

namespace SupportHub.Core.Ai;

/// <summary>The parsed JSON object of a structured-output response.</summary>
public sealed record StructuredResult(JsonElement Output, TokenUsage Usage);

/// <summary>
/// Minimal client for the Anthropic Messages API (<c>POST /v1/messages</c>). Every call is a <c>chat</c> span with the
/// OpenTelemetry GenAI attributes and logs its token usage, so spend can be charted per model and purpose.
/// </summary>
public sealed class AnthropicClient(HttpClient http, IOptions<AnthropicOptions> options, ILogger<AnthropicClient> logger)
{
    /// <param name="operation">What the call is for (e.g. <c>query_rewrite</c>); recorded with its token usage.</param>
    /// <param name="maxTokens">Includes thinking tokens on models that think by default (e.g. Claude Haiku 5.5).</param>
    /// <param name="effort">
    /// <c>output_config.effort</c> (<c>low</c>, <c>medium</c>, …); not sent when empty. Models without effort support
    /// (e.g. Claude Haiku 4.5) reject it, so leave it empty for them.
    /// </param>
    public async Task<string> CompleteTextAsync(
        string operation, string model, string system, string user, int maxTokens, string? effort, CancellationToken cancellationToken)
    {
        var request = new JsonObject
        {
            ["model"] = model,
            ["max_tokens"] = maxTokens,
            ["system"] = system,
            ["messages"] = new JsonArray(UserMessage(JsonValue.Create(user)!))
        };
        if (!string.IsNullOrWhiteSpace(effort))
        {
            request["output_config"] = new JsonObject { ["effort"] = effort };
        }

        using var response = await SendAsync(operation, model, request, cancellationToken);
        var root = response.RootElement;
        var text = string.Concat(root.GetProperty("content").EnumerateArray()
            .Where(block => block.GetProperty("type").GetString() == "text")
            .Select(block => block.GetProperty("text").GetString())).Trim();

        // Thinking counts toward max_tokens; when it uses them all, the answer is empty. Make that visible in the logs
        // instead of silently searching with an empty query.
        var stopReason = root.TryGetProperty("stop_reason", out var reason) ? reason.GetString() : null;
        if (stopReason == "max_tokens")
        {
            logger.LogWarning(
                "Claude {AiOperation} call to {Model} was cut off at max_tokens ({MaxTokens}); answer length {AnswerLength}",
                operation, model, maxTokens, text.Length);
        }
        return text;
    }

    /// <summary>
    /// Asks for a JSON object matching <paramref name="schema"/> via structured outputs (<c>output_config.format</c>)
    /// and returns it parsed. Fails when the response was cut off or declined.
    /// </summary>
    /// <param name="operation">What the call is for (e.g. <c>draft</c>); recorded with its token usage.</param>
    /// <param name="cachedSystem">
    /// System prompt blocks, sent in order; the prefix up to the last block is marked for prompt caching, so keep them
    /// byte-stable (e.g. shared rules, then a tenant's shop rules: one cached prefix per tenant).
    /// </param>
    /// <param name="schema">JSON schema within the structured-output limits (<c>additionalProperties: false</c>, no numeric constraints).</param>
    public Task<StructuredResult> CompleteJsonAsync(
        string operation, string model, IReadOnlyList<string> cachedSystem, string user, JsonObject schema, int maxTokens, CancellationToken cancellationToken) =>
        CompleteJsonAsync(operation, model, cachedSystem, JsonValue.Create(user)!, schema, maxTokens, effort: null, cancellationToken);

    /// <summary>As above, with the user turn given as content blocks (for example an <c>image</c> block before a <c>text</c> block).</summary>
    /// <param name="effort"><c>output_config.effort</c>; not sent when empty.</param>
    public Task<StructuredResult> CompleteJsonAsync(
        string operation, string model, string cachedSystem, JsonArray userContent, JsonObject schema, int maxTokens, string? effort,
        CancellationToken cancellationToken) =>
        CompleteJsonAsync(operation, model, [cachedSystem], (JsonNode)userContent, schema, maxTokens, effort, cancellationToken);

    private async Task<StructuredResult> CompleteJsonAsync(
        string operation, string model, IReadOnlyList<string> cachedSystem, JsonNode userContent, JsonObject schema, int maxTokens, string? effort,
        CancellationToken cancellationToken)
    {
        var outputConfig = new JsonObject
        {
            ["format"] = new JsonObject { ["type"] = "json_schema", ["schema"] = schema.DeepClone() }
        };
        if (!string.IsNullOrWhiteSpace(effort))
        {
            outputConfig["effort"] = effort;
        }
        var system = new JsonArray([.. cachedSystem.Select(text => (JsonNode)new JsonObject { ["type"] = "text", ["text"] = text })]);
        system[^1]!["cache_control"] = new JsonObject { ["type"] = "ephemeral" };
        var request = new JsonObject
        {
            ["model"] = model,
            ["max_tokens"] = maxTokens,
            ["system"] = system,
            ["messages"] = new JsonArray(UserMessage(userContent.DeepClone())),
            ["output_config"] = outputConfig
        };

        using var response = await SendAsync(operation, model, request, cancellationToken);
        var root = response.RootElement;
        var stopReason = root.TryGetProperty("stop_reason", out var reason) ? reason.GetString() : null;
        if (stopReason is "max_tokens" or "refusal")
        {
            throw new InvalidOperationException(stopReason == "max_tokens"
                ? $"The model's answer was cut off at max_tokens ({maxTokens}); raise Anthropic:MaxTokens"
                : "The model declined the request (stop_reason: refusal)");
        }

        var text = string.Concat(root.GetProperty("content").EnumerateArray()
            .Where(block => block.GetProperty("type").GetString() == "text")
            .Select(block => block.GetProperty("text").GetString()));
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new InvalidOperationException($"The model returned no JSON output (stop_reason: {stopReason ?? "unknown"})");
        }

        using var output = JsonDocument.Parse(text);
        return new StructuredResult(output.RootElement.Clone(), ReadUsage(root));
    }

    private async Task<JsonDocument> SendAsync(string operation, string model, JsonObject body, CancellationToken cancellationToken)
    {
        // OpenTelemetry GenAI semantic conventions: span "chat {model}" with gen_ai.* attributes.
        using var activity = Telemetry.Source.StartActivity($"chat {model}", ActivityKind.Client);
        activity?.SetTag("gen_ai.operation.name", "chat");
        activity?.SetTag("gen_ai.provider.name", "anthropic");
        activity?.SetTag("gen_ai.request.model", model);
        activity?.SetTag("supporthub.ai.operation", operation);

        var settings = options.Value;
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(settings.BaseUrl.WithTrailingSlash()), "v1/messages"))
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.Add("x-api-key", settings.ApiKey);
        request.Headers.Add("anthropic-version", settings.ApiVersion);
        using var response = await http.SendAsync(request, cancellationToken);
        var payload = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            activity?.SetStatus(ActivityStatusCode.Error, $"HTTP {(int)response.StatusCode}");
            throw new HttpRequestException(
                $"Anthropic API returned {(int)response.StatusCode}: {Truncate(payload, 500)}", null, response.StatusCode);
        }

        var document = JsonDocument.Parse(payload);
        var usage = ReadUsage(document.RootElement);
        activity?.SetTag("gen_ai.usage.input_tokens", usage.InputTokens);
        activity?.SetTag("gen_ai.usage.output_tokens", usage.OutputTokens);
        activity?.SetTag("gen_ai.usage.cache_read.input_tokens", usage.CacheReadTokens);
        activity?.SetTag("gen_ai.usage.cache_creation.input_tokens", usage.CacheWriteTokens);
        var cost = EstimateCostUsd(usage, settings.Prices.GetValueOrDefault(model));
        activity?.SetTag("supporthub.ai.estimated_cost_usd", cost);
        logger.LogInformation(
            "Claude {AiOperation} call to {Model} used {InputTokens} input, {OutputTokens} output, {CacheReadTokens} cache read and {CacheWriteTokens} cache write tokens (estimated {EstimatedCostUsd} USD)",
            operation, model, usage.InputTokens, usage.OutputTokens, usage.CacheReadTokens, usage.CacheWriteTokens, cost);
        return document;
    }

    /// <summary>Estimated cost in USD from list prices per million tokens; 0 when the model has no price.</summary>
    internal static double EstimateCostUsd(TokenUsage usage, ModelPrice? price)
    {
        if (price is null)
        {
            return 0;
        }
        var micro = (usage.InputTokens * price.Input) + (usage.OutputTokens * price.Output)
                    + (usage.CacheReadTokens * price.CacheRead) + (usage.CacheWriteTokens * price.CacheWrite);
        return (double)Math.Round(micro / 1_000_000m, 8);
    }

    /// <param name="content">A string, or an array of content blocks.</param>
    private static JsonObject UserMessage(JsonNode content) => new() { ["role"] = "user", ["content"] = content };

    private static TokenUsage ReadUsage(JsonElement root)
    {
        if (!root.TryGetProperty("usage", out var usage))
        {
            return new TokenUsage(0, 0, 0, 0);
        }

        int Read(string name) => usage.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetInt32() : 0;
        return new TokenUsage(
            Read("input_tokens"),
            Read("output_tokens"),
            Read("cache_read_input_tokens"),
            Read("cache_creation_input_tokens"));
    }

    private static string Truncate(string value, int length) => value.Length <= length ? value : value[..length];
}
