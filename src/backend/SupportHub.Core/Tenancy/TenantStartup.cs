using Microsoft.Extensions.Hosting;
using SupportHub.Common.Tenancy;
using SupportHub.DataLayer.Mongo;
using SupportHub.DataLayer.Tenancy;

namespace SupportHub.Core.Tenancy;

/// <summary>
/// Seeds the tenant catalog and creates every tenant's indexes. Registered before the background workers, so this has
/// finished before any of them starts.
/// </summary>
internal sealed class TenantStartup(
    TenantSettings tenants,
    ITenantContext tenantContext,
    TenantCatalog catalog,
    MongoIndexInitializer indexes) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await catalog.SeedAsync(tenants.All, cancellationToken);
        foreach (var tenant in tenants.All)
        {
            using (tenantContext.Enter(tenant))
            {
                await indexes.CreateAsync(cancellationToken);
            }
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
