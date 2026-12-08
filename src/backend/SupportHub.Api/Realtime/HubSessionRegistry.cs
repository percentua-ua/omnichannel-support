using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;

namespace SupportHub.Api.Realtime;

/// <summary>The open hub connections of this instance by session, so a revoked session's connections can be closed (AUTH-028).</summary>
internal sealed class HubSessionRegistry
{
    private readonly ConcurrentDictionary<string, HubSessionConnection> _connections = new();

    public void Add(string sessionId, HubCallerContext context) =>
        _connections[context.ConnectionId] = new HubSessionConnection(sessionId, context);

    public void Remove(string connectionId) => _connections.TryRemove(connectionId, out _);

    public IReadOnlyList<HubSessionConnection> Snapshot() => [.. _connections.Values];
}
