using System.Text;
using Mapster;
using Microsoft.AspNetCore.Http.HttpResults;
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
            return TypedResults.Ok(new KnowledgeStatusDto(chunkCount, states.Adapt<List<SyncStateDto>>()));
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
                : TypedResults.Problem("A knowledge sync is already queued.", statusCode: StatusCodes.Status409Conflict);
        });

        MapDocuments(knowledge.MapGroup("/documents"));

        knowledge.MapGet("/search", async Task<Results<Ok<List<KnowledgeHitDto>>, ProblemHttpResult>> (
            string q, int? limit, KnowledgeSearchService search, CancellationToken ct) =>
        {
            try
            {
                var hits = await search.SearchAsync(q, Math.Clamp(limit ?? 5, 1, 20), ct);
                return TypedResults.Ok(hits.Adapt<List<KnowledgeHitDto>>());
            }
            catch (SearchUnavailableException ex)
            {
                return TypedResults.Problem($"Search is unavailable: {ex.Message}", statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        });

        return app;
    }

    /// <summary>KNW-005..007: Markdown files uploaded into the knowledge base.</summary>
    private static void MapDocuments(RouteGroupBuilder documents)
    {
        documents.MapGet("/", async (KnowledgeDocumentService service, CancellationToken ct) =>
            TypedResults.Ok((await service.ListAsync(ct)).Adapt<List<KnowledgeDocumentDto>>()));

        documents.MapPost("/", async Task<Results<Ok<List<KnowledgeDocumentDto>>, ProblemHttpResult>> (
                IFormFileCollection files, KnowledgeDocumentService service, CancellationToken ct) =>
            {
                var uploads = new List<KnowledgeUpload>();
                foreach (var file in files)
                {
                    if (file.Length > KnowledgeUploadRules.MaxFileBytes)
                    {
                        return TypedResults.Problem(
                            $"'{file.FileName}' is larger than {KnowledgeUploadRules.MaxFileBytes / 1024} KB.", statusCode: StatusCodes.Status400BadRequest);
                    }
                    using var buffer = new MemoryStream((int)file.Length);
                    await file.CopyToAsync(buffer, ct);
                    uploads.Add(new KnowledgeUpload(file.FileName, buffer.ToArray()));
                }

                var result = await service.UploadAsync(uploads, ct);
                return result.Error is null
                    ? TypedResults.Ok(result.Documents.Adapt<List<KnowledgeDocumentDto>>())
                    : TypedResults.Problem(result.Error, statusCode: StatusCodes.Status400BadRequest);
            })
            // A JSON API without cookies: antiforgery tokens would only get in the way of curl uploads.
            .DisableAntiforgery()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        documents.MapGet("/{id:objectId}/content", async Task<Results<FileContentHttpResult, NotFound>> (
            string id, KnowledgeDocumentService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } document
                ? TypedResults.File(Encoding.UTF8.GetBytes(document.Content), "text/markdown; charset=utf-8")
                : TypedResults.NotFound())
            .Produces<string>(StatusCodes.Status200OK, "text/markdown");

        documents.MapDelete("/{id:objectId}", async Task<Results<NoContent, NotFound>> (string id, KnowledgeDocumentService service, CancellationToken ct) =>
            await service.DeleteAsync(id, ct) ? TypedResults.NoContent() : TypedResults.NotFound());
    }
}
