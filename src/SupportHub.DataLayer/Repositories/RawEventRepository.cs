using MongoDB.Bson;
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
}
