namespace SupportHub.Common.Dtos;

/// <summary>Pushed to inbox clients over SignalR; they refetch the affected data.</summary>
/// <param name="Entity"><c>conversation</c>, <c>message</c> or <c>draft</c>.</param>
public sealed record InboxChangeDto(string Entity, string Id, string? ConversationId);
