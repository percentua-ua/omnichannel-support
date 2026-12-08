using Microsoft.AspNetCore.Authorization;
using Mapster;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using SupportHub.Auth;
using SupportHub.Api.Mapping;
using SupportHub.Common.Dtos;
using SupportHub.Common.Enums;
using SupportHub.Core.Inbox;
using SupportHub.Core.Integrations;

namespace SupportHub.Api.Controllers;

/// <summary>Conversations, messages, drafts and WhatsApp templates of the tenant in the route.</summary>
[ApiController]
[Route("api/t/{tenantId}")]
[Authorize(Policy = AuthPolicies.TenantOperator)]
public sealed class InboxController(InboxQueries queries, ReplyService replies, TimeProvider clock) : ControllerBase
{
    private const int MaxPageSize = 100;

    [HttpGet("conversations")]
    [Tags("Conversations")]
    public async Task<Ok<List<ConversationDto>>> ListConversations(ConversationStatus? status, DateTime? before, int? limit, CancellationToken ct)
    {
        var items = await queries.ListConversationsAsync(status, before?.ToUniversalTime(), PageSize(limit), ct);
        return TypedResults.Ok(items.AdaptAt<List<ConversationDto>>(clock.GetUtcNow().UtcDateTime));
    }

    [HttpGet("conversations/{id:objectId}")]
    [Tags("Conversations")]
    public async Task<Results<Ok<ConversationDetailsDto>, NotFound>> GetConversation(string id, CancellationToken ct)
    {
        var conversation = await queries.GetConversationAsync(id, ct);
        if (conversation is null)
        {
            return TypedResults.NotFound();
        }
        var contact = await queries.GetContactAsync(conversation.ContactId, ct);
        return TypedResults.Ok(new ConversationDetailsDto(conversation.AdaptAt<ConversationDto>(clock.GetUtcNow().UtcDateTime), contact?.Adapt<ContactDto>()));
    }

    /// <summary>INB-030: the conversation and everything stored for it, for good. Open inboxes hear of it from the change stream.</summary>
    [HttpDelete("conversations/{id:objectId}")]
    [Tags("Conversations")]
    [Authorize(Policy = AuthPolicies.TenantAdmin)]
    public async Task<Results<NoContent, NotFound>> DeleteConversation(string id, [FromServices] ConversationDeletionService deletion, CancellationToken ct) =>
        await deletion.DeleteAsync(id, ct) ? TypedResults.NoContent() : TypedResults.NotFound();

    [HttpGet("conversations/{id:objectId}/messages")]
    [Tags("Conversations")]
    public async Task<Ok<List<MessageDto>>> ListMessages(string id, DateTime? before, int? limit, CancellationToken ct) =>
        TypedResults.Ok((await queries.ListMessagesAsync(id, before?.ToUniversalTime(), PageSize(limit), ct)).Adapt<List<MessageDto>>());

    [HttpGet("conversations/{id:objectId}/draft")]
    [Tags("Conversations")]
    public async Task<Results<Ok<DraftDto>, NoContent>> GetDraft(string id, CancellationToken ct) =>
        await queries.GetPendingDraftAsync(id, ct) is { } draft ? TypedResults.Ok(draft.Adapt<DraftDto>()) : TypedResults.NoContent();

    [HttpPost("conversations/{id:objectId}/messages")]
    [Tags("Conversations")]
    public async Task<Results<Accepted<MessageDto>, NotFound, ProblemHttpResult>> SendMessage(string id, SendMessageRequest request, CancellationToken ct) =>
        (await replies.SendManualAsync(id, request.Text ?? "", ct)).ToHttp();

    [HttpPost("conversations/{id:objectId}/messages/template")]
    [Tags("Conversations")]
    public async Task<Results<Accepted<MessageDto>, NotFound, ProblemHttpResult>> SendTemplate(string id, SendTemplateRequest request, CancellationToken ct) =>
        (await replies.SendTemplateAsync(id, request.Name ?? "", request.Language ?? "", request.Parameters ?? [], ct)).ToHttp();

    [HttpGet("channels/whatsapp/templates")]
    [Tags("Channels")]
    public async Task<Ok<List<WhatsAppTemplateDto>>> ListWhatsAppTemplates([FromServices] IMessageTemplateCatalog catalog, CancellationToken ct) =>
        TypedResults.Ok((await catalog.GetApprovedAsync(ct)).Adapt<List<WhatsAppTemplateDto>>());

    [HttpPost("conversations/{id:objectId}/read")]
    [Tags("Conversations")]
    public async Task<Results<NoContent, NotFound>> MarkRead(string id, CancellationToken ct) =>
        await replies.MarkReadAsync(id, ct) ? TypedResults.NoContent() : TypedResults.NotFound();

    [HttpPost("conversations/{id:objectId}/status")]
    [Tags("Conversations")]
    public async Task<Results<NoContent, NotFound>> SetStatus(string id, SetStatusRequest request, CancellationToken ct) =>
        await replies.SetStatusAsync(id, request.Status, ct) ? TypedResults.NoContent() : TypedResults.NotFound();

    [HttpPost("conversations/{id:objectId}/drafts/regenerate")]
    [Tags("Conversations")]
    public async Task<Results<Accepted, NotFound>> RegenerateDraft(string id, CancellationToken ct) =>
        await replies.RequestDraftAsync(id, ct) ? TypedResults.Accepted((string?)null) : TypedResults.NotFound();

    // IMG-042: images kept for operators until they expire (Images:RetentionDays).
    [HttpGet("messages/{id:objectId}/attachments/{index:int}/image")]
    [Tags("Conversations")]
    [ProducesResponseType<byte[]>(StatusCodes.Status200OK, "image/jpeg", "image/png")]
    public async Task<Results<FileContentHttpResult, NotFound>> GetAttachmentImage(string id, int index, CancellationToken ct)
    {
        var image = await queries.GetAttachmentImageAsync(id, index, ct);
        if (image is null)
        {
            return TypedResults.NotFound();
        }
        Response.Headers.CacheControl = "private, max-age=3600";
        return TypedResults.File(image.Bytes, image.MimeType);
    }

    [HttpPost("drafts/{id:objectId}/approve")]
    [Tags("Drafts")]
    public async Task<Results<Accepted<MessageDto>, NotFound, ProblemHttpResult>> ApproveDraft(string id, ApproveDraftRequest request, CancellationToken ct) =>
        (await replies.ApproveDraftAsync(id, request.FinalText, ct)).ToHttp();

    [HttpPost("drafts/{id:objectId}/reject")]
    [Tags("Drafts")]
    public async Task<Results<NoContent, NotFound, ProblemHttpResult>> RejectDraft(string id, RejectDraftRequest request, CancellationToken ct) =>
        (await replies.RejectDraftAsync(id, request.Reason, ct)).ToHttp();

    private static int PageSize(int? limit) => Math.Clamp(limit ?? 50, 1, MaxPageSize);
}
