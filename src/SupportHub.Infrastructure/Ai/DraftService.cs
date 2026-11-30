using System.Text.Json;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using SupportHub.Core.Domain;
using SupportHub.Infrastructure.Knowledge;
using SupportHub.Infrastructure.Mongo;

namespace SupportHub.Infrastructure.Ai;

/// <summary>Conversation → search query → knowledge retrieval → Claude draft with citations.</summary>
public sealed class DraftService(
    MongoContext context,
    AnthropicClient claude,
    KnowledgeSearchService search,
    IOptions<AnthropicOptions> options,
    TimeProvider clock)
{
    private const int HistoryLimit = 20;
    private const int SourceCount = 5;
    private const int QueryMaxTokens = 200;

    /// <returns>The new draft, or null when the last message is not from the customer (nothing to answer).</returns>
    public async Task<Draft?> GenerateAsync(string conversationId, CancellationToken cancellationToken)
    {
        var history = await context.Messages.Find(x => x.ConversationId == conversationId)
            .SortByDescending(x => x.SentAt)
            .Limit(HistoryLimit)
            .ToListAsync(cancellationToken);
        history.Reverse();

        if (history.Count == 0 || history[^1].Direction != MessageDirection.Inbound)
        {
            return null;
        }

        var settings = options.Value;
        var transcript = DraftPrompts.Transcript(history);
        var query = await claude.CompleteTextAsync("query_rewrite", settings.FastModel, DraftPrompts.QueryRewriteSystem, transcript, QueryMaxTokens, cancellationToken);
        var hits = string.IsNullOrWhiteSpace(query)
            ? []
            : await search.SearchAsync(query, SourceCount, cancellationToken);

        var result = await claude.CompleteJsonAsync(
            "draft",
            settings.Model,
            DraftPrompts.DraftSystem,
            DraftPrompts.DraftUser(transcript, hits),
            DraftPrompts.DraftSchema,
            settings.MaxTokens,
            cancellationToken);

        var draft = BuildDraft(conversationId, history, query, hits, result, settings.Model);
        await SaveAsync(draft, history[^1], cancellationToken);
        return draft;
    }

    private Draft BuildDraft(
        string conversationId, List<Message> history, string query, IReadOnlyList<KnowledgeHit> hits, StructuredResult result, string model)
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
            Language = ReadString(input, "language"),
            SearchQuery = query,
            Citations = citations,
            Status = DraftStatus.Pending,
            Model = model,
            Usage = result.Usage,
            CreatedAt = clock.GetUtcNow().UtcDateTime
        };
    }

    private async Task SaveAsync(Draft draft, Message lastSeen, CancellationToken cancellationToken)
    {
        await context.InTransactionAsync(async (session, ct) =>
        {
            // An agent may have replied while the model was working; then this draft is already outdated.
            var answeredMeanwhile = await context.Messages
                .Find(session, x => x.ConversationId == draft.ConversationId
                                    && x.Direction == MessageDirection.Outbound
                                    && x.CreatedAt > lastSeen.CreatedAt)
                .AnyAsync(ct);
            draft.Status = answeredMeanwhile ? DraftStatus.Superseded : DraftStatus.Pending;

            await context.Drafts.UpdateManyAsync(
                session,
                x => x.ConversationId == draft.ConversationId && x.Status == DraftStatus.Pending,
                Builders<Draft>.Update.Set(x => x.Status, DraftStatus.Superseded),
                cancellationToken: ct);
            await context.Drafts.InsertOneAsync(session, draft, cancellationToken: ct);
            return true;
        }, cancellationToken);
    }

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
