using SupportHub.Core.Domain;
using SupportHub.Infrastructure.Ai;

namespace SupportHub.UnitTests;

public sealed class AiCostTests
{
    private static readonly ModelPrice Sonnet = new() { Input = 2m, Output = 10m, CacheRead = 0.1m, CacheWrite = 2.5m };

    [Fact]
    public void Cost_adds_every_token_kind_at_its_price_per_million()
    {
        var usage = new TokenUsage(InputTokens: 3344, OutputTokens: 280, CacheReadTokens: 1000, CacheWriteTokens: 887);

        var cost = AnthropicClient.EstimateCostUsd(usage, Sonnet);

        // 3344×2 + 280×10 + 1000×0.1 + 887×2.5 = 11805.5 per million
        Assert.Equal(0.0118055, cost, precision: 9);
    }

    [Fact]
    public void Model_without_a_price_costs_nothing()
    {
        Assert.Equal(0, AnthropicClient.EstimateCostUsd(new TokenUsage(1000, 1000, 0, 0), price: null));
    }
}
