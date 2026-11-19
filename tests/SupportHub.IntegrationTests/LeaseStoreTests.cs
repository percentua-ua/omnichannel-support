using Microsoft.Extensions.DependencyInjection;
using SupportHub.Infrastructure.Coordination;

namespace SupportHub.IntegrationTests;

[Collection(MongoCollection.Name)]
public sealed class LeaseStoreTests(MongoFixture mongo)
{
    [Fact]
    [Trait("Req", "JOB-010")]
    public async Task Lease_is_exclusive_until_it_expires()
    {
        await using var app = await mongo.CreateAppAsync();
        var ct = TestContext.Current.CancellationToken;
        var leases = app.Services.GetRequiredService<LeaseStore>();
        var ttl = TimeSpan.FromSeconds(60);

        Assert.True(await leases.TryAcquireAsync("poller", "A", ttl, ct));
        Assert.False(await leases.TryAcquireAsync("poller", "B", ttl, ct));
        Assert.True(await leases.TryAcquireAsync("poller", "A", ttl, ct));

        app.Clock.Advance(TimeSpan.FromSeconds(61));

        Assert.True(await leases.TryAcquireAsync("poller", "B", ttl, ct));
    }
}
