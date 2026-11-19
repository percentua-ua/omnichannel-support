using SupportHub.Core.Channels;
using SupportHub.Core.Domain;
using SupportHub.Infrastructure.Knowledge;

namespace SupportHub.Api.Endpoints;

public sealed record ConversationDto(
    string Id,
    string ContactId,
    ChannelType Channel,
    string Title,
    ConversationStatus Status,
    DateTime LastMessageAt,
    string LastMessagePreview,
    int UnreadCount,
    bool IsDrafting,
    string? LastDraftError,
    ReplyWindowDto ReplyWindow)
{
    public static ConversationDto From(Conversation c, DateTime now) => new(
        c.Id, c.ContactId, c.Channel, c.Title, c.Status, c.LastMessageAt, c.LastMessagePreview, c.UnreadCount,
        IsDrafting: c.DraftDueAt is not null || c.DraftLockedUntil is not null,
        c.LastDraftError,
        ReplyWindowDto.From(Core.Channels.ReplyWindow.For(c.Channel, c.LastInboundAt, now)));
}

/// <summary>CHN-061</summary>
public sealed record ReplyWindowDto(ReplyWindowState State, DateTime? EndsAt)
{
    public static ReplyWindowDto From(ReplyWindow window) => new(window.State, window.EndsAt);
}

public sealed record SendTemplateRequest(string Name, string Language, IReadOnlyList<string>? Parameters);

public sealed record WhatsAppTemplateDto(string Name, string Language, string Body, int ParameterCount);

public sealed record ConversationDetailsDto(ConversationDto Conversation, Contact? Contact);

public sealed record SystemStatusDto(
    IReadOnlyList<ChannelType> Channels,
    string? TelegramMode,
    AiStatusDto Ai,
    EmbeddingsStatusDto Embeddings,
    IReadOnlyList<string> KnowledgeSources);

public sealed record AiStatusDto(bool Enabled, string Model, string FastModel);

public sealed record EmbeddingsStatusDto(bool Enabled, string Model);

public sealed record KnowledgeStatusDto(long ChunkCount, IReadOnlyList<SyncState> Sources);

public sealed record HealthDto(string Status);

public sealed record KnowledgeHitDto(string ChunkId, string Title, IReadOnlyList<string> HeadingPath, string Url, string Text, double Score)
{
    public static KnowledgeHitDto From(KnowledgeHit hit) =>
        new(hit.Chunk.Id, hit.Chunk.Title, hit.Chunk.HeadingPath, hit.Chunk.Url, hit.Chunk.Text, hit.Score);
}

public sealed record SendMessageRequest(string Text);

public sealed record ApproveDraftRequest(string? FinalText);

public sealed record RejectDraftRequest(string? Reason);

public sealed record SetStatusRequest(ConversationStatus Status);

public sealed record KnowledgeSyncRequest(bool Full);
