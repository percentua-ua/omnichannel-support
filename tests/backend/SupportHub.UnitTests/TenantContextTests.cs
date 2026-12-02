using SupportHub.Common.Tenancy;

namespace SupportHub.UnitTests;

public sealed class TenantContextTests
{
    private static readonly TenantInfo Perfume = new("perfume", "Aroma Lane", "", "supporthub_perfume");
    private static readonly TenantInfo Bags = new("bags", "Mira Bags", "", "supporthub_bags");

    [Fact]
    [Trait("Req", "TEN-022")]
    public async Task The_current_tenant_exists_only_inside_its_scope_and_flows_into_tasks()
    {
        var context = new TenantContext();
        Assert.Throws<InvalidOperationException>(() => context.Current);
        Assert.False(context.TryGetCurrent(out _));

        using (context.Enter(Perfume))
        {
            Assert.Same(Perfume, context.Current);
            Assert.Same(Perfume, await Task.Run(() => context.Current, TestContext.Current.CancellationToken));
            using (context.Enter(Bags))
            {
                Assert.Same(Bags, context.Current);
            }
            Assert.Same(Perfume, context.Current);
        }

        Assert.Throws<InvalidOperationException>(() => context.Current);
    }
}
