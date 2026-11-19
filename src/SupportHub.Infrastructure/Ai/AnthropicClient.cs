using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using SupportHub.Core.Domain;

namespace SupportHub.Infrastructure.Ai;

public sealed record ToolDefinition(string Name, string Description, JsonObject InputSchema);

public sealed record ToolCallResult(JsonElement Input, TokenUsage Usage);

/// <summary>Minimal client for the Anthropic Messages API (<c>POST /v1/messages</c>).</summary>
public sealed class AnthropicClient(HttpClient http)
{
    public async Task<string> CompleteTextAsync(string model, string system, string user, int maxTokens, CancellationToken cancellationToken)
    {
        var request = new JsonObject
        {
            ["model"] = model,
            ["max_tokens"] = maxTokens,
            ["system"] = system,
            ["messages"] = new JsonArray(UserMessage(user))
        };

        using var response = await SendAsync(request, cancellationToken);
        var texts = response.RootElement.GetProperty("content").EnumerateArray()
            .Where(block => block.GetProperty("type").GetString() == "text")
            .Select(block => block.GetProperty("text").GetString());
        return string.Concat(texts).Trim();
    }

    /// <summary>Forces the model to answer through <paramref name="tool"/> and returns the tool input (structured output).</summary>
    /// <param name="cachedSystem">Static system prompt, marked for prompt caching.</param>
    public async Task<ToolCallResult> CallToolAsync(
        string model, string cachedSystem, string user, ToolDefinition tool, int maxTokens, CancellationToken cancellationToken)
    {
        var request = new JsonObject
        {
            ["model"] = model,
            ["max_tokens"] = maxTokens,
            ["system"] = new JsonArray(new JsonObject
            {
                ["type"] = "text",
                ["text"] = cachedSystem,
                ["cache_control"] = new JsonObject { ["type"] = "ephemeral" }
            }),
            ["messages"] = new JsonArray(UserMessage(user)),
            ["tools"] = new JsonArray(new JsonObject
            {
                ["name"] = tool.Name,
                ["description"] = tool.Description,
                ["input_schema"] = tool.InputSchema.DeepClone()
            }),
            ["tool_choice"] = new JsonObject { ["type"] = "tool", ["name"] = tool.Name }
        };

        using var response = await SendAsync(request, cancellationToken);
        var root = response.RootElement;
        var toolUse = root.GetProperty("content").EnumerateArray()
            .FirstOrDefault(block => block.GetProperty("type").GetString() == "tool_use"
                                     && block.GetProperty("name").GetString() == tool.Name);
        if (toolUse.ValueKind == JsonValueKind.Undefined)
        {
            var stopReason = root.TryGetProperty("stop_reason", out var reason) ? reason.GetString() : "unknown";
            throw new InvalidOperationException($"Model did not call {tool.Name} (stop_reason: {stopReason})");
        }

        return new ToolCallResult(toolUse.GetProperty("input").Clone(), ReadUsage(root));
    }

    private async Task<JsonDocument> SendAsync(JsonObject body, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync("v1/messages", body, cancellationToken);
        var payload = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"Anthropic API returned {(int)response.StatusCode}: {Truncate(payload, 500)}", null, response.StatusCode);
        }
        return JsonDocument.Parse(payload);
    }

    private static JsonObject UserMessage(string text) => new() { ["role"] = "user", ["content"] = text };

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
