using Microsoft.AspNetCore.SignalR;
using MongoDB.Bson;
using MongoDB.Driver;
using SupportHub.Infrastructure.Mongo;

namespace SupportHub.Api.Realtime;

/// <summary>
/// Pushes inbox changes to connected agents from a MongoDB change stream. Every API instance runs its own stream,
/// so no SignalR backplane is needed. Requires a replica set (atlas-local, Atlas or a self-hosted replica set).
/// </summary>
internal sealed class InboxChangeNotifier(
    MongoContext context,
    IHubContext<InboxHub> hub,
    ILogger<InboxChangeNotifier> logger) : BackgroundService
{
    private static readonly string[] WatchedCollections =
    [
        MongoContext.Collections.Conversations,
        MongoContext.Collections.Messages,
        MongoContext.Collections.Drafts
    ];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        BsonDocument? resumeToken = null;
        var retryDelay = TimeSpan.FromSeconds(2);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var pipeline = new EmptyPipelineDefinition<ChangeStreamDocument<BsonDocument>>()
                    .Match(new BsonDocument
                    {
                        ["ns.coll"] = new BsonDocument("$in", new BsonArray(WatchedCollections)),
                        ["operationType"] = new BsonDocument("$in", new BsonArray { "insert", "update", "replace" })
                    });
                var options = new ChangeStreamOptions
                {
                    FullDocument = ChangeStreamFullDocumentOption.UpdateLookup,
                    ResumeAfter = resumeToken
                };

                using var cursor = await context.Database.WatchAsync(pipeline, options, stoppingToken);
                retryDelay = TimeSpan.FromSeconds(2);
                logger.LogInformation("Watching inbox changes");

                while (await cursor.MoveNextAsync(stoppingToken))
                {
                    foreach (var change in cursor.Current)
                    {
                        await PublishAsync(change, stoppingToken);
                        resumeToken = change.ResumeToken;
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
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
                await Task.Delay(retryDelay, stoppingToken);
                retryDelay = TimeSpan.FromSeconds(Math.Min(retryDelay.TotalSeconds * 2, 60));
            }
        }
    }

    private Task PublishAsync(ChangeStreamDocument<BsonDocument> change, CancellationToken ct)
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
        return hub.Clients.All.SendAsync(InboxHub.ChangedEvent, new InboxChange(entity, id, conversationId), ct);
    }
}
