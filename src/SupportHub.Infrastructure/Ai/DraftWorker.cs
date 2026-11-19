using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using SupportHub.Core.Domain;
using SupportHub.Infrastructure.Mongo;

namespace SupportHub.Infrastructure.Ai;

/// <summary>
/// Generates drafts for conversations whose debounce window (<see cref="Conversation.DraftDueAt"/>) has passed.
/// Messages arriving during generation set a new due time, so the conversation is picked up again afterwards.
/// </summary>
internal sealed class DraftWorker(
    MongoContext context,
    DraftService drafts,
    IOptions<AnthropicOptions> options,
    TimeProvider clock,
    ILogger<DraftWorker> logger) : BackgroundService
{
    private static readonly TimeSpan IdleDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(3);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.IsEnabled)
        {
            logger.LogWarning("Anthropic:ApiKey is not set; AI drafts are disabled");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var conversation = await ClaimNextAsync(stoppingToken);
                if (conversation is null)
                {
                    await Task.Delay(IdleDelay, stoppingToken);
                    continue;
                }
                await GenerateAsync(conversation, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Draft loop failed; retrying shortly");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private Task<Conversation?> ClaimNextAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var filter = Builders<Conversation>.Filter.Lte(x => x.DraftDueAt, now)
                     & Builders<Conversation>.Filter.Or(
                         Builders<Conversation>.Filter.Eq(x => x.DraftLockedUntil, null),
                         Builders<Conversation>.Filter.Lt(x => x.DraftLockedUntil, now));
        var update = Builders<Conversation>.Update
            .Set(x => x.DraftDueAt, null)
            .Set(x => x.DraftLockedUntil, now.Add(Lease));

        return context.Conversations.FindOneAndUpdateAsync<Conversation?>(filter, update, new FindOneAndUpdateOptions<Conversation, Conversation?>
        {
            Sort = Builders<Conversation>.Sort.Ascending(x => x.DraftDueAt),
            ReturnDocument = ReturnDocument.After
        }, ct);
    }

    private async Task GenerateAsync(Conversation conversation, CancellationToken stoppingToken)
    {
        string? error = null;
        try
        {
            var draft = await drafts.GenerateAsync(conversation.Id, stoppingToken);
            if (draft is not null)
            {
                logger.LogInformation("Draft {DraftId} for conversation {ConversationId} (confidence {Confidence:0.00}, needs human: {NeedsHuman})",
                    draft.Id, conversation.Id, draft.Confidence, draft.NeedsHuman);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Draft generation failed for conversation {ConversationId}", conversation.Id);
            error = ex.Message;
        }
        finally
        {
            await context.Conversations.UpdateOneAsync(
                x => x.Id == conversation.Id,
                Builders<Conversation>.Update
                    .Set(x => x.DraftLockedUntil, null)
                    .Set(x => x.LastDraftError, error),
                cancellationToken: CancellationToken.None);
        }
    }
}
