namespace SupportHub.DataLayer.Entities;

/// <summary>A Markdown file uploaded through the API or admin UI; indexed by the <c>uploads</c> knowledge source.</summary>
public sealed class KnowledgeDocument
{
    public string Id { get; set; } = default!;

    /// <summary>Unique; uploading a file with the same name replaces this document.</summary>
    public string FileName { get; set; } = default!;

    /// <summary>The first <c># H1</c>, or the file name without extension.</summary>
    public string Title { get; set; } = "";

    public string Content { get; set; } = "";

    public int SizeBytes { get; set; }

    /// <summary>Changes with the content; the sync re-indexes the document when it does.</summary>
    public string ContentHash { get; set; } = "";

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
