using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using MongoDB.Driver;
using SupportHub.Common.Dtos;

namespace SupportHub.DataLayer.Mongo;

/// <summary>Changes to conversations, messages and drafts, as they are committed.</summary>
public interface IInboxChangeFeed
{
    /// <summary>
    /// Calls <paramref name="onChange"/> for every change until <paramref name="cancellationToken"/> is cancelled.
    /// Reconnects with backoff and resumes where it stopped.
    /// </summary>
    Task WatchAsync(Func<InboxChangeDto, CancellationToken, Task> onChange, CancellationToken cancellationToken);
}

/// <summary>
/// A MongoDB change stream on the database. Every API instance runs its own, so no SignalR backplane is needed.
/// Requires a replica set (atlas-local, Atlas or a self-hosted replica set).
/// </summary>
internal sealed class MongoInboxChangeFeed(MongoContext context, ILogger<MongoInboxChangeFeed> logger) : IInboxChangeFeed
{
    private static readonly string[] WatchedCollections =
    [
        MongoContext.Collections.Conversations,
        MongoContext.Collections.Messages,
        MongoContext.Collections.Drafts
    ];

    public async Task WatchAsync(Func<InboxChangeDto, CancellationToken, Task> onChange, CancellationToken cancellationToken)
    {
        BsonDocument? resumeToken = null;
        var retryDelay = TimeSpan.FromSeconds(2);

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var pipeline = new EmptyPipelineDefinition<ChangeStreamDocument<BsonDocument>>()
                    .Match(new BsonDocument("$or", new BsonArray
                    {
                        new BsonDocument
                        {
                            ["ns.coll"] = new BsonDocument("$in", new BsonArray(WatchedCollections)),
                            ["operationType"] = new BsonDocument("$in", new BsonArray { "insert", "update", "replace" })
                        },
                        // A deleted conversation (INB-030) is one event; the deletes of its messages and drafts are not sent.
                        new BsonDocument
                        {
                            ["ns.coll"] = MongoContext.Collections.Conversations,
                            ["operationType"] = "delete"
                        }
                    }));
                var options = new ChangeStreamOptions
                {
                    FullDocument = ChangeStreamFullDocumentOption.UpdateLookup,
                    ResumeAfter = resumeToken
                };

                using var cursor = await context.Database.WatchAsync(pipeline, options, cancellationToken);
                retryDelay = TimeSpan.FromSeconds(2);
                logger.LogInformation("Watching inbox changes");

                while (await cursor.MoveNextAsync(cancellationToken))
                {
                    foreach (var change in cursor.Current)
                    {
                        await onChange(ToDto(change), cancellationToken);
                        resumeToken = change.ResumeToken;
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (MongoCommandException ex) when (ex.CodeName is "ChangeStreamHistoryLost" or "InvalidResumeToken")
            {
                logger.LogWarning("Change stream resume point lost; restarting from now");
                resumeToken = null;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Inbox change stream failed; retrying in {Delay}", retryDelay);
                await Task.Delay(retryDelay, cancellationToken);
                retryDelay = TimeSpan.FromSeconds(Math.Min(retryDelay.TotalSeconds * 2, 60));
            }
        }
    }

    private static InboxChangeDto ToDto(ChangeStreamDocument<BsonDocument> change)
    {
        var collection = change.CollectionNamespace.CollectionName;
        var id = change.DocumentKey["_id"].ToString()!;
        var conversationId = collection == MongoContext.Collections.Conversations
            ? id
            : change.FullDocument?.GetValue("conversationId", BsonNull.Value) is { IsString: true } value ? value.AsString : null;

        var entity = collection switch
        {
            MongoContext.Collections.Conversations => "conversation",
            MongoContext.Collections.Messages => "message",
            _ => "draft"
        };
        return new InboxChangeDto(entity, id, conversationId);
    }
}
