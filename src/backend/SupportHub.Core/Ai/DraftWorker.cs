using System.Diagnostics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SupportHub.Common.Observability;
using SupportHub.Common.Tenancy;
using SupportHub.Core.Tenancy;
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
    TenantSettings tenants,
    ITenantContext tenantContext,
    TimeProvider clock,
    ILogger<DraftWorker> logger) : BackgroundService
{
    private static readonly TimeSpan IdleDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ErrorDelay = TimeSpan.FromSeconds(5);

    /// <summary>How long the lock outlives the last renewal; two renewals in a row may fail without losing it.</summary>
    internal static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(1);
    internal static readonly TimeSpan RenewEvery = TimeSpan.FromSeconds(20);

    private readonly string _workerId = $"{Environment.MachineName}:{Environment.ProcessId}:{Guid.NewGuid():N}";

    /// <summary>One loop per tenant, inside its tenant (its knowledge and shop rules), so a slow draft of one tenant never holds up another's.</summary>
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(tenants.All.Select(tenant => LoopAsync(tenant, stoppingToken)));

    private async Task LoopAsync(TenantInfo tenant, CancellationToken stoppingToken)
    {
        using var entered = tenantContext.Enter(tenant);
        if (!options.Value.IsEnabled)
        {
            logger.LogWarning("Anthropic:ApiKey of tenant {TenantId} is not set; its AI drafts are disabled", tenant.Id);
        }

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var delay = TimeSpan.Zero;
                try
                {
                    if (!await DraftNextAsync(stoppingToken))
                    {
                        delay = IdleDelay;
                    }
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(ex, "Draft loop failed for tenant {TenantId}; retrying shortly", tenant.Id);
                    delay = ErrorDelay;
                }
                if (delay > TimeSpan.Zero)
                {
                    await Task.Delay(delay, stoppingToken);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    /// <returns>False when the current tenant has no due conversation or no AI configured.</returns>
    private async Task<bool> DraftNextAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.IsEnabled)
        {
            return false;
        }
        var conversation = await conversations.ClaimDueDraftAsync(clock.GetUtcNow().UtcDateTime, LockDuration, _workerId, stoppingToken);
        if (conversation is null)
        {
            return false;
        }
        await GenerateAsync(conversation, stoppingToken);
        return true;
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
