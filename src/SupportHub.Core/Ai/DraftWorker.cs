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
/// <remarks>
/// The conversation stays locked to this worker while it drafts: the lock is short and renewed in the background, so a
/// slow Claude call never lets another worker draft the same conversation, and a crashed worker frees it within a minute.
/// </remarks>
internal sealed class DraftWorker(
    IConversationRepository conversations,
    DraftService drafts,
    IOptions<AnthropicOptions> options,
    TimeProvider clock,
    ILogger<DraftWorker> logger) : BackgroundService
{
    private static readonly TimeSpan IdleDelay = TimeSpan.FromSeconds(1);

    /// <summary>How long the lock outlives the last renewal; two renewals in a row may fail without losing it.</summary>
    internal static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(1);
    internal static readonly TimeSpan RenewEvery = TimeSpan.FromSeconds(20);

    private readonly string _workerId = $"{Environment.MachineName}:{Environment.ProcessId}:{Guid.NewGuid():N}";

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
                var conversation = await conversations.ClaimDueDraftAsync(clock.GetUtcNow().UtcDateTime, LockDuration, _workerId, stoppingToken);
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

        using var draftCancellation = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        var lockKeeper = KeepLockAsync(conversation.Id, draftCancellation);
        string? error = null;
        try
        {
            var draft = await drafts.GenerateAsync(conversation.Id, new DraftLock(_workerId, LockDuration), draftCancellation.Token);
            if (draft is not null)
            {
                activity?.SetTag("supporthub.draft_id", draft.Id);
                activity?.SetTag("supporthub.draft.confidence", draft.Confidence);
                activity?.SetTag("supporthub.draft.needs_human", draft.NeedsHuman);
                logger.LogInformation("Draft {DraftId} for conversation {ConversationId} (confidence {Confidence:0.00}, needs human: {NeedsHuman})",
                    draft.Id, conversation.Id, draft.Confidence, draft.NeedsHuman);
            }
        }
        catch (OperationCanceledException) when (draftCancellation.IsCancellationRequested && !stoppingToken.IsCancellationRequested)
        {
            // KeepLockAsync cancelled the draft: another worker owns the conversation now and drafts it instead.
            activity?.SetStatus(ActivityStatusCode.Error, "Draft lock lost");
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Draft generation failed for conversation {ConversationId}", conversation.Id);
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            error = ex.Message;
        }
        finally
        {
            await draftCancellation.CancelAsync();
            await lockKeeper;
            // Only releases the lock while this worker still owns it.
            await conversations.ReleaseDraftLockAsync(conversation.Id, _workerId, error, CancellationToken.None);
        }
    }

    /// <summary>
    /// Renews the draft lock every <see cref="RenewEvery"/> until <paramref name="draftCancellation"/> is cancelled. When another
    /// worker owns the lock (it expired after this worker stalled), cancels <paramref name="draftCancellation"/>.
    /// </summary>
    private async Task KeepLockAsync(string conversationId, CancellationTokenSource draftCancellation)
    {
        using var timer = new PeriodicTimer(RenewEvery, clock);
        try
        {
            while (await timer.WaitForNextTickAsync(draftCancellation.Token))
            {
                try
                {
                    var until = clock.GetUtcNow().UtcDateTime.Add(LockDuration);
                    if (!await conversations.RenewDraftLockAsync(conversationId, _workerId, until, draftCancellation.Token))
                    {
                        logger.LogWarning("Draft lock for conversation {ConversationId} was taken over; stopping this draft", conversationId);
                        await draftCancellation.CancelAsync();
                        return;
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // A missed renewal is fine; the lock lasts for several more.
                    logger.LogWarning(ex, "Could not renew the draft lock for conversation {ConversationId}", conversationId);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Drafting finished or was stopped.
        }
    }
}
