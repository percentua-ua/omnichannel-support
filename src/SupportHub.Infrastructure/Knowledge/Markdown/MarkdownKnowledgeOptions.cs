namespace SupportHub.Infrastructure.Knowledge.Markdown;

public sealed class MarkdownKnowledgeOptions
{
    public const string SectionName = "MarkdownKnowledge";

    /// <summary>Folder with <c>*.md</c> files (searched recursively). Relative paths resolve against the app content root.</summary>
    public string Path { get; set; } = "";

    /// <summary>Optional base for citation links, e.g. the folder URL in your git host. Without it citations show the file path.</summary>
    public string BaseUrl { get; set; } = "";

    public bool IsEnabled => !string.IsNullOrWhiteSpace(Path);
}
