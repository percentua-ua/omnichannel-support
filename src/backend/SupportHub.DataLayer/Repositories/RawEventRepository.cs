using MongoDB.Bson;
using MongoDB.Driver;
using SupportHub.Common.Enums;
using SupportHub.DataLayer.Mongo;
using SupportHub.DataLayer.Transactions;

namespace SupportHub.DataLayer.Repositories;

internal sealed class RawEventRepository(MongoContext context) : IRawEventRepository
{
    public async Task<string> InsertAsync(
        ChannelType channel, string rawJson, DateTime receivedAt, IDbSession session, CancellationToken cancellationToken)
    {
        var id = ObjectId.GenerateNewId();
        await context.RawEvents.InsertOneAsync(session.Handle(), new BsonDocument
        {
            ["_id"] = id,
            ["channel"] = channel.ToString(),
            ["receivedAt"] = receivedAt,
            ["payload"] = BsonDocument.Parse(rawJson)
        }, cancellationToken: cancellationToken);
        return id.ToString();
    }

    public Task DeleteAsync(IReadOnlyCollection<string> ids, IDbSession session, CancellationToken cancellationToken)
    {
        var objectIds = ids.Select(id => ObjectId.TryParse(id, out var objectId) ? objectId : (ObjectId?)null).OfType<ObjectId>().ToList();
        return objectIds.Count == 0
            ? Task.CompletedTask
            : context.RawEvents.DeleteManyAsync(session.Handle(), Builders<BsonDocument>.Filter.In("_id", objectIds), cancellationToken: cancellationToken);
    }
}
