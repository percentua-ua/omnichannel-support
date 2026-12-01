using SupportHub.Common.Enums;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Transactions;

namespace SupportHub.DataLayer.Repositories;

/// <summary>What an inbound customer message changes on its conversation.</summary>
/// <param name="DraftDueAt">When the debounced draft should be generated.</param>
/// <param name="DraftTraceParent">Trace of the message, continued by draft generation.</param>
public sealed record InboundActivity(
    ChannelType Channel,
    string ExternalChatId,
    string ContactId,
    string Title,
    DateTime SentAt,
    string Preview,
    DateTime Now,
    DateTime DraftDueAt,
    string? DraftTraceParent);

public interface IConversationRepository
{
    Task<Conversation?> GetAsync(string id, CancellationToken cancellationToken);

    /// <summary>Most recent activity first, paged by <paramref name="before"/>.</summary>
    Task<List<Conversation>> ListAsync(ConversationStatus? status, DateTime? before, int limit, CancellationToken cancellationToken);

    /// <summary>Creates or updates the conversation of a chat: waiting for an operator, one more unread message, draft due.</summary>
    Task<Conversation> UpsertForInboundAsync(InboundActivity activity, IDbSession session, CancellationToken cancellationToken);

    /// <summary>An operator reply was queued: now waiting for the customer, nothing unread, no draft due.</summary>
    Task RecordOutboundAsync(string id, DateTime at, string preview, IDbSession session, CancellationToken cancellationToken);

    /// <summary>
    /// Claims the conversation whose draft has been due longest and is not locked by another worker; clears its due time
    /// and locks it for <paramref name="lease"/>.
    /// </summary>
    Task<Conversation?> ClaimDueDraftAsync(DateTime now, TimeSpan lease, CancellationToken cancellationToken);

    /// <summary>Releases the draft lock and records the generation error, or clears it when <paramref name="error"/> is null.</summary>
    Task ReleaseDraftLockAsync(string id, string? error, CancellationToken cancellationToken);

    /// <summary>Asks for a new draft at <paramref name="dueAt"/> and clears the last draft error.</summary>
    /// <returns>False when the conversation does not exist.</returns>
    Task<bool> ScheduleDraftAsync(string id, DateTime dueAt, CancellationToken cancellationToken);

    /// <returns>False when the conversation does not exist.</returns>
    Task<bool> SetStatusAsync(string id, ConversationStatus status, CancellationToken cancellationToken);

    /// <returns>False when the conversation does not exist.</returns>
    Task<bool> MarkReadAsync(string id, CancellationToken cancellationToken);
}
