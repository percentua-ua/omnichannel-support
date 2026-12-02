using SupportHub.Core.Knowledge;

namespace SupportHub.UnitTests;

[Trait("Req", "KNW-030")]
public sealed class RankFusionTests
{
    [Fact]
    public void Documents_found_by_both_retrievers_rank_first()
    {
        var fused = RankFusion.Reciprocal([["a", "b", "c"], ["c", "d"]]);

        Assert.Equal("c", fused[0].Id);
        Assert.Equal(1.0 / 63 + 1.0 / 61, fused[0].Score, precision: 10);
        // b and d share rank 2 in one list each; ties are ordered by id.
        Assert.Equal(["c", "a", "b", "d"], fused.Select(f => f.Id));
    }

    [Fact]
    public void Empty_rankings_produce_no_results() =>
        Assert.Empty(RankFusion.Reciprocal([[], []]));
}
