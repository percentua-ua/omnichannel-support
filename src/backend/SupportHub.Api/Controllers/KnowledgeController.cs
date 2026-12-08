using System.ComponentModel.DataAnnotations;
using System.Text;
using Mapster;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SupportHub.Auth;
using SupportHub.Common.Dtos;
using SupportHub.Core.Knowledge;
using SupportHub.DataLayer.Repositories;

namespace SupportHub.Api.Controllers;

/// <summary>The tenant's knowledge base: sync, search and uploaded Markdown documents (KNW-005..007).</summary>
[ApiController]
[Route("api/t/{tenantId}/knowledge")]
[Authorize(Policy = AuthPolicies.TenantOperator)]
[Tags("Knowledge")]
public sealed class KnowledgeController(KnowledgeDocumentService documents) : ControllerBase
{
    [HttpGet("status")]
    public async Task<Ok<KnowledgeStatusDto>> GetStatus(
        [FromServices] ISyncStateRepository syncStates, [FromServices] IKnowledgeChunkRepository chunks, CancellationToken ct)
    {
        var states = await syncStates.ListAsync(ct);
        var chunkCount = await chunks.EstimatedCountAsync(ct);
        return TypedResults.Ok(new KnowledgeStatusDto(chunkCount, states.Adapt<List<SyncStateDto>>()));
    }

    [HttpPost("sync")]
    [Authorize(Policy = AuthPolicies.TenantAdmin)]
    [AllowServiceToken]
    public async Task<Results<Accepted, ProblemHttpResult>> Sync(
        KnowledgeSyncRequest request,
        [FromServices] KnowledgeSyncTrigger trigger,
        [FromServices] IEnumerable<IKnowledgeSource> sources,
        [FromServices] IEmbeddingClient embedder,
        CancellationToken ct)
    {
        if (!sources.Any(s => s.IsEnabled) || !embedder.IsEnabled)
        {
            return TypedResults.Problem(
                "Configure a knowledge source (MarkdownKnowledge or Confluence) and an embeddings provider (Voyage:ApiKey, or Embeddings:Provider = Ollama) before syncing.",
                statusCode: StatusCodes.Status409Conflict);
        }
        return await trigger.TriggerAsync(request.Full, ct)
            ? TypedResults.Accepted((string?)null)
            : TypedResults.Problem("A knowledge sync is already queued.", statusCode: StatusCodes.Status409Conflict);
    }

    [HttpGet("search")]
    public async Task<Results<Ok<List<KnowledgeHitDto>>, ProblemHttpResult>> Search(
        [BindRequired] string q, int? limit, [FromServices] KnowledgeSearchService search, CancellationToken ct)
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
    }

    [HttpGet("documents")]
    public async Task<Ok<List<KnowledgeDocumentDto>>> ListDocuments(CancellationToken ct) =>
        TypedResults.Ok((await documents.ListAsync(ct)).Adapt<List<KnowledgeDocumentDto>>());

    [HttpPost("documents")]
    [Authorize(Policy = AuthPolicies.TenantAdmin)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<Results<Ok<List<KnowledgeDocumentDto>>, ProblemHttpResult>> UploadDocuments([Required] IFormFileCollection files, CancellationToken ct)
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

        var result = await documents.UploadAsync(uploads, ct);
        return result.Error is null
            ? TypedResults.Ok(result.Documents.Adapt<List<KnowledgeDocumentDto>>())
            : TypedResults.Problem(result.Error, statusCode: StatusCodes.Status400BadRequest);
    }

    [HttpGet("documents/{id:objectId}/content")]
    [ProducesResponseType<string>(StatusCodes.Status200OK, "text/markdown")]
    public async Task<Results<FileContentHttpResult, NotFound>> GetDocumentContent(string id, CancellationToken ct) =>
        await documents.GetAsync(id, ct) is { } document
            ? TypedResults.File(Encoding.UTF8.GetBytes(document.Content), "text/markdown; charset=utf-8")
            : TypedResults.NotFound();

    [HttpDelete("documents/{id:objectId}")]
    [Authorize(Policy = AuthPolicies.TenantAdmin)]
    public async Task<Results<NoContent, NotFound>> DeleteDocument(string id, CancellationToken ct) =>
        await documents.DeleteAsync(id, ct) ? TypedResults.NoContent() : TypedResults.NotFound();
}
