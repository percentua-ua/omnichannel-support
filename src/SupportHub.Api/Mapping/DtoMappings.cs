using SupportHub.Common.Dtos;
using SupportHub.Core.Inbox;
using SupportHub.Core.Integrations;
using SupportHub.Core.Knowledge;
using SupportHub.DataLayer.Entities;

namespace SupportHub.Api.Mapping;

/// <summary>Entities and core results to the DTOs the API returns. The API never serializes entities directly.</summary>
internal static class DtoMappings
{
    public static ConversationDto ToDto(this Conversation c, DateTime now) => new(
        c.Id, c.ContactId, c.Channel, c.Title, c.Status, c.LastMessageAt, c.LastMessagePreview, c.UnreadCount,
        IsDrafting: c.DraftDueAt is not null || c.DraftLockedUntil is not null,
        c.LastDraftError,
        ReplyWindow.For(c.Channel, c.LastInboundAt, now).ToDto());

    public static ReplyWindowDto ToDto(this ReplyWindow window) => new(window.State, window.EndsAt);

    public static ContactDto ToDto(this Contact c) => new(
        c.Id,
        c.DisplayName,
        [.. c.Identities.Select(i => new ContactIdentityDto(i.Channel, i.ExternalId, i.Username))],
        c.CreatedAt,
        c.UpdatedAt);

    public static MessageDto ToDto(this Message m) => new(
        m.Id,
        m.ConversationId,
        m.Channel,
        m.ExternalId,
        m.Direction,
        m.AuthorType,
        m.AuthorId,
        m.Text,
        [.. m.Attachments.Select(a => new AttachmentDto(a.Type, a.ExternalFileId, a.MimeType, a.FileName))],
        m.SentAt,
        m.CreatedAt,
        m.DeliveryStatus,
        m.DeliveryError,
        m.RawEventId,
        m.DraftId,
        m.Template is { } t ? new MessageTemplateDto(t.Name, t.Language, t.Parameters) : null);

    public static DraftDto ToDto(this Draft d) => new(
        d.Id,
        d.ConversationId,
        d.TriggerMessageIds,
        d.Text,
        d.Confidence,
        d.NeedsHuman,
        d.Reason,
        d.Language,
        d.SearchQuery,
        [.. d.Citations.Select(c => new CitationDto(c.ChunkId, c.Title, c.Url))],
        d.Status,
        d.FinalText,
        d.RejectReason,
        d.ReviewedAt,
        d.Model,
        new TokenUsageDto(d.Usage.InputTokens, d.Usage.OutputTokens, d.Usage.CacheReadTokens, d.Usage.CacheWriteTokens),
        d.CreatedAt);

    public static JobDto ToDto(this Job j) => new(
        j.Id, j.Type, j.Payload, j.Status, j.RunAt, j.Attempts, j.MaxAttempts,
        j.LockedBy, j.LockedUntil, j.LastError, j.CreatedAt, j.CompletedAt, j.TraceParent);

    public static SyncStateDto ToDto(this SyncState s) => new(
        s.Id, s.LastRunAt, s.LastSuccessAt, s.DocumentsSeen, s.DocumentsChanged, s.DocumentsDeleted, s.ChunksWritten, s.LastError);

    public static KnowledgeHitDto ToDto(this KnowledgeHit hit) =>
        new(hit.Chunk.Id, hit.Chunk.Title, hit.Chunk.HeadingPath, hit.Chunk.Url, hit.Chunk.Text, hit.Score);

    public static WhatsAppTemplateDto ToDto(this ApprovedTemplate t) => new(t.Name, t.Language, t.Body, t.ParameterCount);
}
