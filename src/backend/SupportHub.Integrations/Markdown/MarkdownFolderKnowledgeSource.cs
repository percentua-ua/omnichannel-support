using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using SupportHub.Core.Knowledge;

namespace SupportHub.Integrations.Markdown;

/// <summary>A folder of Markdown files (typically a git repo) as a knowledge source. The file content hash is the version.</summary>
internal sealed class MarkdownFolderKnowledgeSource(IOptions<MarkdownKnowledgeOptions> options, IHostEnvironment environment) : IKnowledgeSource
{
    public string Name => "markdown";

    public bool IsEnabled => options.Value.IsEnabled;

    private string RootPath => Path.GetFullPath(options.Value.Path, environment.ContentRootPath);

    public async IAsyncEnumerable<SourceDocumentRef> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var root = RootPath;
        if (!Directory.Exists(root))
        {
            // Failing here (instead of listing nothing) keeps a wrong path from wiping the index.
            throw new DirectoryNotFoundException($"Markdown knowledge folder not found: {root}");
        }

        var files = Directory.EnumerateFiles(root, "*.md", SearchOption.AllDirectories).Order(StringComparer.Ordinal);
        foreach (var file in files)
        {
            var content = await File.ReadAllTextAsync(file, cancellationToken);
            var id = Path.GetRelativePath(root, file).Replace('\\', '/');
            var title = MarkdownSectionParser.Parse(content).Title ?? Path.GetFileNameWithoutExtension(file);

            yield return new SourceDocumentRef(id, Hash(content), title, BuildUrl(id), Scope(id, root));
        }
    }

    public async Task<IReadOnlyList<DocumentSection>> LoadSectionsAsync(SourceDocumentRef document, CancellationToken cancellationToken)
    {
        var content = await File.ReadAllTextAsync(Path.Combine(RootPath, document.Id), cancellationToken);
        return MarkdownSectionParser.Parse(content).Sections;
    }

    private string BuildUrl(string id) =>
        string.IsNullOrWhiteSpace(options.Value.BaseUrl) ? id : $"{options.Value.BaseUrl.TrimEnd('/')}/{id}";

    private static string Scope(string id, string root)
    {
        var slash = id.IndexOf('/');
        return slash > 0 ? id[..slash] : new DirectoryInfo(root).Name;
    }

    private static string Hash(string content) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)))[..16];
}
