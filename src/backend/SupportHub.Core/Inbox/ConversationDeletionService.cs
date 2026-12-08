using Microsoft.Extensions.Logging;
using SupportHub.DataLayer.Repositories;
using SupportHub.DataLayer.Transactions;

namespace SupportHub.Core.Inbox;

/// <summary>
/// Hard-deletes a conversation of the current tenant with everything stored for it, in one transaction (INB-030). Jobs
/// running at that moment are not stopped; their handlers find the message gone and end without writing.
/// </summary>
public sealed class ConversationDeletionService(
    IUnitOfWork unitOfWork,
    IConversationRepository conversations,
    IMessageRepository messages,
    IDraftRepository drafts,
    IAttachmentImageRepository images,
    IRawEventRepository rawEvents,
    IJobRepository jobs,
    IContactRepository contacts,
    ILogger<ConversationDeletionService> logger)
{
    /// <returns>False when the conversation does not exist.</returns>
    public async Task<bool> DeleteAsync(string id, CancellationToken cancellationToken)
    {
        var deleted = await unitOfWork.InTransactionAsync(async (session, ct) =>
        {
            var conversation = await conversations.DeleteAsync(id, session, ct);
            if (conversation is null)
            {
                return null;
            }
            var removed = await messages.DeleteByConversationAsync(id, session, ct);
            await drafts.DeleteByConversationAsync(id, session, ct);
            await images.DeleteForMessagesAsync(removed.MessageIds, session, ct);
            await rawEvents.DeleteAsync(removed.RawEventIds, session, ct);
            await jobs.DeleteNotRunningForConversationAsync(id, session, ct);
            // The contact goes with its last conversation; a contact still in another chat stays.
            var contactDeleted = !await conversations.AnyForContactAsync(conversation.ContactId, session, ct);
            if (contactDeleted)
            {
                await contacts.DeleteAsync(conversation.ContactId, session, ct);
            }
            return new { removed.MessageIds.Count, ContactDeleted = contactDeleted };
        }, cancellationToken);

        if (deleted is null)
        {
            return false;
        }
        // Ids and counts only: the conversation held customer data, and the log must not keep any of it.
        logger.LogInformation("Conversation {ConversationId} deleted with {MessageCount} messages (contact deleted: {ContactDeleted})",
            id, deleted.Count, deleted.ContactDeleted);
        return true;
    }
}
