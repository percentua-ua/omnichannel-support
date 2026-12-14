using System.Net;
using System.Net.Http.Json;
using SupportHub.Common.Dtos;

namespace SupportHub.ApiTests;

/// <summary>NFR-010 with MongoDB unreachable (ApiFactory points it at port 1); the healthy case is in the integration tests.</summary>
public sealed class HealthTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    [Trait("Req", "NFR-010")]
    public async Task Liveness_is_ok_and_readiness_is_503_without_error_details_when_MongoDB_is_down()
    {
        using var client = await factory.ClientAsAsync(null);

        using var live = await client.GetAsync(new Uri("/health", UriKind.Relative), Ct);
        using var ready = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        var text = await ready.Content.ReadAsStringAsync(Ct);
        var body = await ready.Content.ReadFromJsonAsync<ReadinessDto>(Ct);
        Assert.Equal("Unhealthy", body!.Status);
        var mongo = Assert.Single(body.Checks);
        Assert.Equal(new HealthCheckEntryDto("mongodb", "Unhealthy"), mongo);
        Assert.DoesNotContain("Exception", text, StringComparison.Ordinal);
        Assert.DoesNotContain("localhost", text, StringComparison.Ordinal);
    }
}
