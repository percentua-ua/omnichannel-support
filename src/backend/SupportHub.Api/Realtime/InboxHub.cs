using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using SupportHub.Auth;

namespace SupportHub.Api.Realtime;

/// <summary>
/// Server → client only. Clients refetch the affected data when they receive <see cref="ChangedEvent"/>. Each connection
/// joins its tenant's group, so it only hears about that tenant's changes.
/// </summary>
[Authorize(Policy = AuthPolicies.TenantOperator)]
internal sealed class InboxHub(HubSessionRegistry sessions) : Hub
{
    public const string Route = "/hubs/t/{tenantId}/inbox";
    public const string ChangedEvent = "inboxChanged";

    public static string Group(string tenantId) => $"tenant:{tenantId}";

    /// <summary>The route only matches known tenants (<see cref="TenantResolution"/>), so the id is valid here.</summary>
    public override Task OnConnectedAsync()
    {
        // AUTH-028: tracked so the connection can be closed when its session ends; the service token has no session.
        if (Context.User?.FindFirstValue(AuthSchemes.SessionClaim) is { Length: > 0 } sessionId)
        {
            sessions.Add(sessionId, Context);
        }
        return Groups.AddToGroupAsync(Context.ConnectionId, Group((string)Context.GetHttpContext()!.GetRouteValue(TenantResolution.RouteValue)!));
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        sessions.Remove(Context.ConnectionId);
        return base.OnDisconnectedAsync(exception);
    }
}
