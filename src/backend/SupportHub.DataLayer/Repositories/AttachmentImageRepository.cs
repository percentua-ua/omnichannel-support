using MongoDB.Bson;
using MongoDB.Driver;
using SupportHub.DataLayer.Mongo;

namespace SupportHub.DataLayer.Repositories;

internal sealed class AttachmentImageRepository(MongoContext context) : IAttachmentImageRepository
{
    public Task SaveAsync(string messageId, int index, StoredImage image, DateTime createdAt, DateTime expireAt, CancellationToken cancellationToken)
    {
        var id = Key(messageId, index);
        return context.AttachmentImages.ReplaceOneAsync(
            Builders<BsonDocument>.Filter.Eq("_id", id),
            new BsonDocument
            {
                ["_id"] = id,
                ["messageId"] = messageId,
                ["attachmentIndex"] = index,
                ["mimeType"] = image.MimeType,
                ["size"] = image.Bytes.Length,
                ["bytes"] = new BsonBinaryData(image.Bytes),
                ["createdAt"] = createdAt,
                ["expireAt"] = expireAt
            },
            new ReplaceOptions { IsUpsert = true },
            cancellationToken);
    }

    public async Task<StoredImage?> GetAsync(string messageId, int index, DateTime now, CancellationToken cancellationToken)
    {
        var filter = Builders<BsonDocument>.Filter.Eq("_id", Key(messageId, index))
                     & Builders<BsonDocument>.Filter.Gt("expireAt", now);
        var document = await context.AttachmentImages.Find(filter).FirstOrDefaultAsync(cancellationToken);
        return document is null ? null : new StoredImage(document["mimeType"].AsString, document["bytes"].AsByteArray);
    }

    private static string Key(string messageId, int index) => $"{messageId}:{index}";
}
