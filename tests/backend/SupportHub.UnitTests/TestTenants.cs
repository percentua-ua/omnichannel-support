using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using SupportHub.Common.Tenancy;
using SupportHub.Core;
using SupportHub.Core.Ai;
using SupportHub.Core.Tenancy;
using SupportHub.DataLayer;
using SupportHub.Integrations;

namespace SupportHub.UnitTests;

/// <summary>The real service registrations for one tenant, <see cref="Id"/>, without a database.</summary>
internal static class TestTenants
{
    public const string Id = "test";

    /// <param name="tenantSettings">The tenant's settings, without the <c>Tenants:test:</c> prefix.</param>
    public static IServiceCollection Services(IDictionary<string, string?> tenantSettings)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Mongo:ConnectionString"] = "mongodb://localhost:1",
            [$"Tenants:{Id}:Name"] = "Test shop",
            [$"Tenants:{Id}:Mongo:Database"] = "supporthub_unit"
        };
        foreach (var (key, value) in tenantSettings)
        {
            settings[$"Tenants:{Id}:{key}"] = value;
        }
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var tenants = TenantSettings.Load(configuration, AppContext.BaseDirectory);
        return new ServiceCollection().AddLogging()
            .AddSingleton<IHostEnvironment>(new HostingEnvironment { ContentRootPath = AppContext.BaseDirectory })
            .AddDataLayer(configuration)
            .AddCore(configuration, tenants)
            .AddIntegrations(configuration, tenants);
    }

    /// <summary>
    /// The default prompts, with the tenant entered on the catalog's own context: it stays entered for the calling test.
    /// </summary>
    public static PromptCatalog DefaultPrompts()
    {
        var tenantContext = new TenantContext();
        tenantContext.Enter(new TenantInfo(Id, "Test shop", "", "supporthub_unit"));
        return new PromptCatalog(TenantSettings.None, tenantContext);
    }

    /// <summary>
    /// Builds the provider and enters the tenant. Deliberately not async: the calling test runs inside the tenant from
    /// here on (a tenant entered inside an async method would not flow back to the caller).
    /// </summary>
    public static ServiceProvider BuildAndEnter(this IServiceCollection services)
    {
        var provider = services.BuildServiceProvider();
        provider.GetRequiredService<ITenantContext>().Enter(provider.GetRequiredService<TenantSettings>().Find(Id)!);
        return provider;
    }
}
