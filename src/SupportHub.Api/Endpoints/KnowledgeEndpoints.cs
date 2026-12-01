using Microsoft.AspNetCore.Http.HttpResults;
using SupportHub.Api.Mapping;
using SupportHub.Common.Dtos;
using SupportHub.Core.Knowledge;
using SupportHub.DataLayer.Repositories;

namespace SupportHub.Api.Endpoints;

internal static class KnowledgeEndpoints
{
    public static IEndpointRouteBuilder MapKnowledgeEndpoints(this IEndpointRouteBuilder app)
    {
        var knowledge = app.MapGroup("/api/knowledge").WithTags("Knowledge");

        knowledge.MapGet("/status", async (ISyncStateRepository syncStates, IKnowledgeChunkRepository chunks, CancellationToken ct) =>
        {
            var states = await syncStates.ListAsync(ct);
            var chunkCount = await chunks.EstimatedCountAsync(ct);
            return TypedResults.Ok(new KnowledgeStatusDto(chunkCount, [.. states.Select(s => s.ToDto())]));
        });

        knowledge.MapPost("/sync", async Task<Results<Accepted, ProblemHttpResult>> (
            KnowledgeSyncRequest request,
            KnowledgeSyncTrigger trigger,
            IEnumerable<IKnowledgeSource> sources,
            IEmbeddingClient embedder,
            CancellationToken ct) =>
        {
            if (!sources.Any() || !embedder.IsEnabled)
            {
                return TypedResults.Problem(
                    "Configure a knowledge source (MarkdownKnowledge or Confluence) and an embeddings provider (Voyage:ApiKey, or Embeddings:Provider = Ollama) before syncing.",
                    statusCode: StatusCodes.Status409Conflict);
            }
            return await trigger.TriggerAsync(request.Full, ct)
                ? TypedResults.Accepted((string?)null)
                : TypedResults.Problem("A knowledge sync is already queued or running.", statusCode: StatusCodes.Status409Conflict);
        });

        knowledge.MapGet("/search", async Task<Results<Ok<List<KnowledgeHitDto>>, ProblemHttpResult>> (
            string q, int? limit, KnowledgeSearchService search, CancellationToken ct) =>
        {
            try
            {
                var hits = await search.SearchAsync(q, Math.Clamp(limit ?? 5, 1, 20), ct);
                return TypedResults.Ok(hits.Select(h => h.ToDto()).ToList());
            }
            catch (SearchUnavailableException ex)
            {
                return TypedResults.Problem($"Search is unavailable: {ex.Message}", statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        });

        return app;
    }
}
