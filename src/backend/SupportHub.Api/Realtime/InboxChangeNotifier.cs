using Microsoft.AspNetCore.SignalR;
using SupportHub.Common.Tenancy;
using SupportHub.Core.Tenancy;
using SupportHub.DataLayer.Mongo;

namespace SupportHub.Api.Realtime;

/// <summary>Pushes each tenant's inbox changes, from its own database's change stream, to that tenant's operators.</summary>
internal sealed class InboxChangeNotifier(
    IInboxChangeFeed feed, IHubContext<InboxHub> hub, TenantSettings tenants, ITenantContext tenantContext) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(tenants.All.Select(tenant => WatchAsync(tenant, stoppingToken)));

    internal async Task WatchAsync(TenantInfo tenant, CancellationToken cancellationToken)
    {
        using var entered = tenantContext.Enter(tenant);
        var group = InboxHub.Group(tenant.Id);
        await feed.WatchAsync((change, ct) => hub.Clients.Group(group).SendAsync(InboxHub.ChangedEvent, change, ct), cancellationToken);
    }
}
