using SupportHub.Common.Enums;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Transactions;

namespace SupportHub.DataLayer.Repositories;

public interface IMessageRepository
{
    Task<Message?> GetAsync(string id, CancellationToken cancellationToken);

    /// <summary>True when the channel message was already stored (redelivered webhook).</summary>
    Task<bool> ExistsAsync(ChannelType channel, string externalId, CancellationToken cancellationToken);

    /// <summary>Newest messages first, paged by <paramref name="before"/>.</summary>
    Task<List<Message>> ListAsync(string conversationId, DateTime? before, int limit, CancellationToken cancellationToken);

    /// <summary>Sets <see cref="Message.Id"/> on <paramref name="message"/>.</summary>
    Task InsertAsync(Message message, IDbSession session, CancellationToken cancellationToken);

    /// <summary>True when any message, inbound or outbound, was created in the conversation after <paramref name="createdAfter"/>.</summary>
    Task<bool> HasMessagesAfterAsync(string conversationId, DateTime createdAfter, IDbSession? session, CancellationToken cancellationToken);

    Task MarkSentAsync(string id, string externalId, DateTime sentAt, CancellationToken cancellationToken);

    Task MarkFailedAsync(string id, string error, CancellationToken cancellationToken);

    /// <summary>Deletes every message of the conversation.</summary>
    /// <returns>The ids of the deleted messages and of their raw events, for deleting what hangs off them.</returns>
    Task<DeletedMessages> DeleteByConversationAsync(string conversationId, IDbSession session, CancellationToken cancellationToken);

    /// <summary>Replaces the attachment at <paramref name="index"/> (image description results, IMG-015).</summary>
    /// <returns>False when the message no longer exists (its conversation was deleted).</returns>
    Task<bool> SetAttachmentAsync(string id, int index, Attachment attachment, CancellationToken cancellationToken);
}
