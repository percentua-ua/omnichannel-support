using SupportHub.Common.Enums;

namespace SupportHub.Common.Dtos;

public sealed record SystemStatusDto(
    IReadOnlyList<ChannelType> Channels,
    string? TelegramMode,
    AiStatusDto Ai,
    EmbeddingsStatusDto Embeddings,
    IReadOnlyList<string> KnowledgeSources);

public sealed record AiStatusDto(bool Enabled, string Model, string FastModel);

public sealed record EmbeddingsStatusDto(bool Enabled, string Model);
