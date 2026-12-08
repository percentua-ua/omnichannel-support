using SupportHub.DataLayer.Transactions;

namespace SupportHub.DataLayer.Repositories;

/// <summary>A prepared image kept for operators (IMG-040).</summary>
public sealed record StoredImage(string MimeType, byte[] Bytes);

/// <summary>
/// Prepared images in <c>attachment_images</c>, one document per attachment. Each document carries its own
/// <c>expireAt</c>, and a TTL index deletes it then.
/// </summary>
public interface IAttachmentImageRepository
{
    /// <summary>Inserts or replaces the image of attachment <paramref name="index"/> of message <paramref name="messageId"/>.</summary>
    Task SaveAsync(string messageId, int index, StoredImage image, DateTime createdAt, DateTime expireAt, CancellationToken cancellationToken);

    /// <summary>Deletes the images of every attachment of the messages.</summary>
    /// <param name="session">Null outside a transaction (a job cleaning up after a deleted conversation).</param>
    Task DeleteForMessagesAsync(IReadOnlyCollection<string> messageIds, IDbSession? session, CancellationToken cancellationToken);

    /// <summary>Null when there is no image or it has expired (the TTL monitor deletes documents up to a minute late).</summary>
    Task<StoredImage?> GetAsync(string messageId, int index, DateTime now, CancellationToken cancellationToken);
}
