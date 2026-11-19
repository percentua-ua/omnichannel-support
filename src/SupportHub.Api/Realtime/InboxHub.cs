using Microsoft.AspNetCore.SignalR;

namespace SupportHub.Api.Realtime;

/// <summary>Server → client only. Clients refetch the affected data when they receive <see cref="ChangedEvent"/>.</summary>
public sealed class InboxHub : Hub
{
    public const string Route = "/hubs/inbox";
    public const string ChangedEvent = "inboxChanged";
}

public sealed record InboxChange(string Entity, string Id, string? ConversationId);
