using Microsoft.AspNetCore.SignalR;

namespace SupportHub.Api.Realtime;

/// <summary>
/// Server → client only. Clients refetch the affected data when they receive <see cref="ChangedEvent"/>. Each connection
/// joins its tenant's group, so it only hears about that tenant's changes.
/// </summary>
public sealed class InboxHub : Hub
{
    public const string Route = "/hubs/t/{tenantId}/inbox";
    public const string ChangedEvent = "inboxChanged";

    public static string Group(string tenantId) => $"tenant:{tenantId}";

    /// <summary>The route only matches known tenants (<see cref="TenantResolution"/>), so the id is valid here.</summary>
    public override Task OnConnectedAsync() =>
        Groups.AddToGroupAsync(Context.ConnectionId, Group((string)Context.GetHttpContext()!.GetRouteValue(TenantResolution.RouteValue)!));
}
