using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using SupportHub.Common.Observability;

namespace SupportHub.IntegrationTests;

[Collection(MongoCollection.Name)]
public sealed class MongoHealthCheckTests(MongoFixture mongo)
{
    [Fact]
    [Trait("Req", "NFR-010")]
    public async Task Readiness_is_healthy_while_MongoDB_answers()
    {
        await using var app = await mongo.CreateAppAsync();
        var health = app.Services.GetRequiredService<HealthCheckService>();

        var report = await health.CheckHealthAsync(c => c.Tags.Contains(HealthCheckTags.Ready), TestContext.Current.CancellationToken);

        Assert.Equal(HealthStatus.Healthy, report.Status);
        Assert.Equal(HealthStatus.Healthy, report.Entries["mongodb"].Status);
    }
}
