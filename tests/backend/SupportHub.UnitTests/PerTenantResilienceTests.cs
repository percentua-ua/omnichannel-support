using Microsoft.Extensions.DependencyInjection;
using SupportHub.Common.Tenancy;
using SupportHub.Core.Http;

namespace SupportHub.UnitTests;

public sealed class PerTenantResilienceTests
{
    private sealed class SampleClient(HttpClient http)
    {
        public HttpClient Http { get; } = http;
    }

    [Fact]
    [Trait("Req", "TEN-030")]
    public void A_per_tenant_client_can_be_created_outside_a_tenant()
    {
        // Singletons (and so their typed clients) are often resolved at startup, before any tenant is entered;
        // building the resilience handler runs the pipeline selector once and must not throw there.
        var services = new ServiceCollection().AddLogging().AddSingleton<ITenantContext, TenantContext>();
        services.AddHttpClient<SampleClient>().AddSlowApiResilienceHandler().PerTenant();
        using var provider = services.BuildServiceProvider();

        var client = provider.GetRequiredService<SampleClient>();

        Assert.NotNull(client.Http);
    }
}
