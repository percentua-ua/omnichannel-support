using SupportHub.Common.Enums;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Repositories;

namespace SupportHub.Core.Inbox;

/// <summary>Read side of the inbox, for the operator UI.</summary>
public sealed class InboxQueries(
    IConversationRepository conversations,
    IMessageRepository messages,
    IDraftRepository drafts,
    IContactRepository contacts)
{
    public Task<List<Conversation>> ListConversationsAsync(
        ConversationStatus? status, DateTime? before, int limit, CancellationToken cancellationToken) =>
        conversations.ListAsync(status, before, limit, cancellationToken);

    public Task<Conversation?> GetConversationAsync(string id, CancellationToken cancellationToken) =>
        conversations.GetAsync(id, cancellationToken);

    /// <summary>Newest messages first, paged by <paramref name="before"/>.</summary>
    public Task<List<Message>> ListMessagesAsync(string conversationId, DateTime? before, int limit, CancellationToken cancellationToken) =>
        messages.ListAsync(conversationId, before, limit, cancellationToken);

    public Task<Draft?> GetPendingDraftAsync(string conversationId, CancellationToken cancellationToken) =>
        drafts.GetPendingAsync(conversationId, cancellationToken);

    public Task<Contact?> GetContactAsync(string id, CancellationToken cancellationToken) =>
        contacts.GetAsync(id, cancellationToken);
}
