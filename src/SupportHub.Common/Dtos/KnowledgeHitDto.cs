namespace SupportHub.Common.Dtos;

public sealed record KnowledgeHitDto(string ChunkId, string Title, IReadOnlyList<string> HeadingPath, string Url, string Text, double Score);
