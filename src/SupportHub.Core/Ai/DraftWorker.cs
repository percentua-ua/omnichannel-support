using System.Diagnostics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SupportHub.Common.Observability;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Repositories;

namespace SupportHub.Core.Ai;

/// <summary>
/// Generates drafts for conversations whose debounce window (<see cref="Conversation.DraftDueAt"/>) has passed.
/// Messages arriving during generation set a new due time, so the conversation is picked up again afterwards.
/// </summary>
internal sealed class DraftWorker(
    IConversationRepository conversations,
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

    private Task<Conversation?> ClaimNextAsync(CancellationToken ct) =>
        conversations.ClaimDueDraftAsync(clock.GetUtcNow().UtcDateTime, Lease, ct);

    private async Task GenerateAsync(Conversation conversation, CancellationToken stoppingToken)
    {
        using var activity = Telemetry.StartFrom("draft.generate", ActivityKind.Consumer, conversation.DraftTraceParent);
        activity?.SetTag("supporthub.conversation_id", conversation.Id);
        activity?.SetTag("supporthub.channel", conversation.Channel.ToString());
        using var scope = logger.BeginScope(new Dictionary<string, object>
        {
            ["ConversationId"] = conversation.Id,
            ["Channel"] = conversation.Channel.ToString()
        });

        string? error = null;
        try
        {
            var draft = await drafts.GenerateAsync(conversation.Id, stoppingToken);
            if (draft is not null)
            {
                activity?.SetTag("supporthub.draft_id", draft.Id);
                activity?.SetTag("supporthub.draft.confidence", draft.Confidence);
                activity?.SetTag("supporthub.draft.needs_human", draft.NeedsHuman);
                logger.LogInformation("Draft {DraftId} for conversation {ConversationId} (confidence {Confidence:0.00}, needs human: {NeedsHuman})",
                    draft.Id, conversation.Id, draft.Confidence, draft.NeedsHuman);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Draft generation failed for conversation {ConversationId}", conversation.Id);
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            error = ex.Message;
        }
        finally
        {
            await conversations.ReleaseDraftLockAsync(conversation.Id, error, CancellationToken.None);
        }
    }
}
