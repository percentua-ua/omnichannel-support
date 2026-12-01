namespace SupportHub.Common.Dtos;

/// <summary>An uploaded Markdown knowledge file, without its content.</summary>
/// <param name="Title">The first <c># H1</c> of the file, or its name without extension.</param>
public sealed record KnowledgeDocumentDto(string Id, string FileName, string Title, int SizeBytes, DateTime CreatedAt, DateTime UpdatedAt);
