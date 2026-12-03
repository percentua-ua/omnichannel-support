using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SupportHub.Common.Enums;
using SupportHub.Core.Images;
using SupportHub.Core.Knowledge;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Repositories;
using SupportHub.DataLayer.Transactions;

namespace SupportHub.Core.Ai;

/// <summary>The draft lock a worker holds on the conversation while drafting (DRF-001).</summary>
/// <param name="Owner">The worker id stored in <c>draftLockedBy</c>.</param>
/// <param name="Duration">How far a renewal pushes the lock's expiry.</param>
public sealed record DraftLock(string Owner, TimeSpan Duration);

/// <summary>Conversation → search query → knowledge retrieval → Claude draft with citations.</summary>
public sealed class DraftService(
    IUnitOfWork unitOfWork,
    IConversationRepository conversations,
    IMessageRepository messages,
    IDraftRepository drafts,
    AnthropicClient claude,
    KnowledgeSearchService search,
    IOptions<AnthropicOptions> options,
    IOptions<ImageOptions> imageOptions,
    PromptCatalog prompts,
    NbuExchangeRates exchangeRates,
    TimeProvider clock,
    ILogger<DraftService> logger)
{
    private const int HistoryLimit = 20;
    private const int SourceCount = 5;
    // Room for the model's thinking plus a one-line query (Claude Haiku 5.5 thinks by default; DRF-004).
    private const int QueryMaxTokens = 1024;

    /// <param name="draftLock">The lock the caller holds; the draft is saved only while it still holds it.</param>
    /// <returns>
    /// The new draft, or null when there is nothing to answer: the last message is not from the customer, a newer
    /// message arrived before the expensive draft call (the next draft, already due, covers it), or the lock was taken
    /// over by another worker before saving.
    /// </returns>
    public async Task<Draft?> GenerateAsync(string conversationId, DraftLock draftLock, CancellationToken cancellationToken)
    {
        var history = await messages.ListAsync(conversationId, before: null, HistoryLimit, cancellationToken);
        history.Reverse();

        if (history.Count == 0 || history[^1].Direction != MessageDirection.Inbound)
        {
            return null;
        }

        // IMG-021: give image descriptions a moment; after Images:DraftWait the draft goes ahead with "[photo]".
        var now = clock.GetUtcNow().UtcDateTime;
        if (ImageDraftWait.ShouldPostpone(history, now, imageOptions.Value.DraftWait))
        {
            await conversations.ScheduleDraftAsync(conversationId, now.Add(ImageDraftWait.PostponeBy), cancellationToken);
            logger.LogDebug("Draft for conversation {ConversationId} postponed: image descriptions are pending", conversationId);
            return null;
        }

        var settings = options.Value;
        var transcript = DraftPrompts.Transcript(history);
        var query = await claude.CompleteTextAsync("query_rewrite", settings.FastModel, prompts.Get(PromptCatalog.QueryRewriteSystem), transcript, QueryMaxTokens, settings.FastModelEffort, cancellationToken);
        var hits = string.IsNullOrWhiteSpace(query)
            ? []
            : await search.SearchAsync(query, SourceCount, cancellationToken);

        // The customer may have written again (or an operator replied) while the query was rewritten and searched.
        // Then this draft would be thrown away (DRF-008), so skip the Sonnet call; the conversation is due again and
        // the next draft covers every message.
        if (await messages.HasMessagesAfterAsync(conversationId, history[^1].CreatedAt, session: null, cancellationToken))
        {
            logger.LogInformation("Draft for conversation {ConversationId} skipped: a newer message arrived while drafting", conversationId);
            return null;
        }

        var rates = await exchangeRates.GetAsync(cancellationToken);
        var result = await claude.CompleteJsonAsync(
            "draft",
            settings.Model,
            DraftPrompts.DraftSystemBlocks(prompts),
            DraftPrompts.DraftUser(transcript, hits, rates),
            DraftPrompts.DraftSchema,
            settings.MaxTokens,
            cancellationToken);

        var draft = BuildDraft(conversationId, history, query, hits, result, settings.Model, clock.GetUtcNow().UtcDateTime);
        if (!await SaveAsync(draft, history[^1], draftLock, cancellationToken))
        {
            logger.LogWarning("Draft for conversation {ConversationId} discarded: another worker took over the draft lock", conversationId);
            return null;
        }
        return draft;
    }

    /// <summary>The draft from the model's structured output (DRF-005..007, DRF-011); missing fields fall back to empty values.</summary>
    internal static Draft BuildDraft(
        string conversationId, List<Message> history, string query, IReadOnlyList<KnowledgeHit> hits, StructuredResult result, string model,
        DateTime createdAt)
    {
        var input = result.Output;
        var citations = ReadSourceIds(input)
            .Where(id => id >= 1 && id <= hits.Count)
            .Distinct()
            .Select(id => hits[id - 1].Chunk)
            .Select(chunk => new Citation(chunk.Id, chunk.Title, chunk.Url))
            .ToList();

        var triggerIds = history
            .AsEnumerable()
            .Reverse()
            .TakeWhile(m => m.Direction == MessageDirection.Inbound)
            .Select(m => m.Id)
            .Reverse()
            .ToList();

        return new Draft
        {
            ConversationId = conversationId,
            TriggerMessageIds = triggerIds,
            Text = ReadString(input, "answer"),
            Confidence = Math.Clamp(ReadDouble(input, "confidence"), 0, 1),
            NeedsHuman = ReadBool(input, "needs_human") || hits.Count == 0,
            Reason = ReadString(input, "reason"),
            Uncovered = ReadString(input, "uncovered"),
            Language = ReadString(input, "language"),
            SearchQuery = query,
            Citations = citations,
            Status = DraftStatus.Pending,
            Model = model,
            Usage = result.Usage,
            CreatedAt = createdAt
        };
    }

    /// <returns>False when the lock was taken over; then nothing is saved.</returns>
    private Task<bool> SaveAsync(Draft draft, Message lastSeen, DraftLock draftLock, CancellationToken cancellationToken) =>
        unitOfWork.InTransactionAsync(async (session, ct) =>
        {
            // Fencing: only the worker that still owns the lock may save. A worker that stalled past its lock (long GC
            // pause, frozen VM, lost connection) finds another owner here and its draft is dropped.
            var stillOwner = await conversations.RenewDraftLockAsync(
                draft.ConversationId, draftLock.Owner, clock.GetUtcNow().UtcDateTime.Add(draftLock.Duration), ct, session);
            if (!stillOwner)
            {
                return false;
            }

            // While the model was working, an operator may have replied (the draft is no longer needed) or the customer
            // may have written again (a draft covering that message is already due). Either way this draft is outdated
            // and is stored as Obsolete, so operators never see it.
            var outdated = await messages.HasMessagesAfterAsync(draft.ConversationId, lastSeen.CreatedAt, session, ct);
            draft.Status = outdated ? DraftStatus.Obsolete : DraftStatus.Pending;

            await drafts.MarkPendingObsoleteAsync(draft.ConversationId, session, ct);
            await drafts.InsertAsync(draft, session, ct);
            return true;
        }, cancellationToken);

    private static IEnumerable<int> ReadSourceIds(JsonElement input) =>
        input.TryGetProperty("source_ids", out var ids) && ids.ValueKind == JsonValueKind.Array
            ? ids.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Number && x.TryGetInt32(out _)).Select(x => x.GetInt32())
            : [];

    private static string ReadString(JsonElement input, string name) =>
        input.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()!.Trim() : "";

    private static double ReadDouble(JsonElement input, string name) =>
        input.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : 0;

    private static bool ReadBool(JsonElement input, string name) =>
        input.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
}
