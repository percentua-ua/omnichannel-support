namespace SupportHub.Common.Dtos;

public sealed record KnowledgeStatusDto(long ChunkCount, IReadOnlyList<SyncStateDto> Sources);
