using Microsoft.Extensions.DependencyInjection;
using SupportHub.DataLayer.Repositories;

namespace SupportHub.IntegrationTests;

[Collection(MongoCollection.Name)]
public sealed class LockRepositoryTests(MongoFixture mongo)
{
    [Fact]
    [Trait("Req", "JOB-010")]
    public async Task Lock_is_exclusive_until_it_expires()
    {
        await using var app = await mongo.CreateAppAsync();
        var ct = TestContext.Current.CancellationToken;
        var locks = app.Services.GetRequiredService<ILockRepository>();
        var ttl = TimeSpan.FromSeconds(60);

        Assert.True(await locks.TryAcquireAsync("poller", "A", ttl, ct));
        Assert.False(await locks.TryAcquireAsync("poller", "B", ttl, ct));
        Assert.True(await locks.TryAcquireAsync("poller", "A", ttl, ct));

        app.Clock.Advance(TimeSpan.FromSeconds(61));

        Assert.True(await locks.TryAcquireAsync("poller", "B", ttl, ct));
    }
}
