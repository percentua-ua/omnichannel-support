using Mapster;
using Microsoft.AspNetCore.Http.HttpResults;
using SupportHub.Api.Mapping;
using SupportHub.Common.Dtos;
using SupportHub.Common.Enums;
using SupportHub.Core.Inbox;
using SupportHub.Core.Integrations;

namespace SupportHub.Api.Endpoints;

internal static class InboxEndpoints
{
    private const int MaxPageSize = 100;

    public static IEndpointRouteBuilder MapInboxEndpoints(this IEndpointRouteBuilder app)
    {
        var conversations = app.MapGroup("/api/conversations").WithTags("Conversations");

        conversations.MapGet("/", async (
            ConversationStatus? status, DateTime? before, int? limit, InboxQueries queries, TimeProvider clock, CancellationToken ct) =>
        {
            var items = await queries.ListConversationsAsync(status, before?.ToUniversalTime(), PageSize(limit), ct);
            var now = clock.GetUtcNow().UtcDateTime;
            return TypedResults.Ok(items.AdaptAt<List<ConversationDto>>(now));
        });

        conversations.MapGet("/{id:objectId}", async Task<Results<Ok<ConversationDetailsDto>, NotFound>> (
            string id, InboxQueries queries, TimeProvider clock, CancellationToken ct) =>
        {
            var conversation = await queries.GetConversationAsync(id, ct);
            if (conversation is null)
            {
                return TypedResults.NotFound();
            }
            var contact = await queries.GetContactAsync(conversation.ContactId, ct);
            return TypedResults.Ok(new ConversationDetailsDto(conversation.AdaptAt<ConversationDto>(clock.GetUtcNow().UtcDateTime), contact?.Adapt<ContactDto>()));
        });

        conversations.MapGet("/{id:objectId}/messages", async (string id, DateTime? before, int? limit, InboxQueries queries, CancellationToken ct) =>
            TypedResults.Ok((await queries.ListMessagesAsync(id, before?.ToUniversalTime(), PageSize(limit), ct)).Adapt<List<MessageDto>>()));

        conversations.MapGet("/{id:objectId}/draft", async Task<Results<Ok<DraftDto>, NoContent>> (string id, InboxQueries queries, CancellationToken ct) =>
            await queries.GetPendingDraftAsync(id, ct) is { } draft ? TypedResults.Ok(draft.Adapt<DraftDto>()) : TypedResults.NoContent());

        conversations.MapPost("/{id:objectId}/messages", async (string id, SendMessageRequest request, ReplyService replies, CancellationToken ct) =>
            (await replies.SendManualAsync(id, request.Text ?? "", ct)).ToHttp());

        conversations.MapPost("/{id:objectId}/messages/template", async (string id, SendTemplateRequest request, ReplyService replies, CancellationToken ct) =>
            (await replies.SendTemplateAsync(id, request.Name ?? "", request.Language ?? "", request.Parameters ?? [], ct)).ToHttp());

        app.MapGet("/api/channels/whatsapp/templates", async (IMessageTemplateCatalog catalog, CancellationToken ct) =>
                TypedResults.Ok((await catalog.GetApprovedAsync(ct)).Adapt<List<WhatsAppTemplateDto>>()))
            .WithTags("Channels");

        conversations.MapPost("/{id:objectId}/read", async Task<Results<NoContent, NotFound>> (string id, ReplyService replies, CancellationToken ct) =>
            await replies.MarkReadAsync(id, ct) ? TypedResults.NoContent() : TypedResults.NotFound());

        conversations.MapPost("/{id:objectId}/status", async Task<Results<NoContent, NotFound>> (string id, SetStatusRequest request, ReplyService replies, CancellationToken ct) =>
            await replies.SetStatusAsync(id, request.Status, ct) ? TypedResults.NoContent() : TypedResults.NotFound());

        conversations.MapPost("/{id:objectId}/drafts/regenerate", async Task<Results<Accepted, NotFound>> (string id, ReplyService replies, CancellationToken ct) =>
            await replies.RequestDraftAsync(id, ct) ? TypedResults.Accepted((string?)null) : TypedResults.NotFound());

        // IMG-042: images kept for operators until they expire (Images:RetentionDays).
        app.MapGet("/api/messages/{id:objectId}/attachments/{index:int}/image", async Task<Results<FileContentHttpResult, NotFound>> (
                string id, int index, InboxQueries queries, HttpContext http, CancellationToken ct) =>
            {
                var image = await queries.GetAttachmentImageAsync(id, index, ct);
                if (image is null)
                {
                    return TypedResults.NotFound();
                }
                http.Response.Headers.CacheControl = "private, max-age=3600";
                return TypedResults.File(image.Bytes, image.MimeType);
            })
            .WithTags("Conversations")
            .Produces<byte[]>(StatusCodes.Status200OK, "image/jpeg", "image/png");

        var drafts = app.MapGroup("/api/drafts").WithTags("Drafts");

        drafts.MapPost("/{id:objectId}/approve", async (string id, ApproveDraftRequest request, ReplyService replies, CancellationToken ct) =>
            (await replies.ApproveDraftAsync(id, request.FinalText, ct)).ToHttp());

        drafts.MapPost("/{id:objectId}/reject", async (string id, RejectDraftRequest request, ReplyService replies, CancellationToken ct) =>
            (await replies.RejectDraftAsync(id, request.Reason, ct)).ToHttp());

        return app;
    }

    private static int PageSize(int? limit) => Math.Clamp(limit ?? 50, 1, MaxPageSize);
}
