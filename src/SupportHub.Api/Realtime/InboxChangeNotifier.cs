using Microsoft.AspNetCore.SignalR;
using SupportHub.DataLayer.Mongo;

namespace SupportHub.Api.Realtime;

/// <summary>Pushes inbox changes from the database to connected operators.</summary>
internal sealed class InboxChangeNotifier(IInboxChangeFeed feed, IHubContext<InboxHub> hub) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        feed.WatchAsync((change, ct) => hub.Clients.All.SendAsync(InboxHub.ChangedEvent, change, ct), stoppingToken);
}
