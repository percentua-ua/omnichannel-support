namespace SupportHub.Core.Knowledge;

/// <param name="Version">Opaque change marker (page version number, content hash, ...). A different value triggers re-indexing.</param>
public sealed record SourceDocumentRef(string Id, string Version, string Title, string Url, string Scope);

public sealed record DocumentSection(IReadOnlyList<string> HeadingPath, string Text);

public interface IKnowledgeSource
{
    string Name { get; }

    /// <summary>False when the current tenant hasn't configured the source.</summary>
    bool IsEnabled => true;

    /// <summary>Lists every document currently in scope; anything not listed is treated as deleted.</summary>
    IAsyncEnumerable<SourceDocumentRef> ListAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<DocumentSection>> LoadSectionsAsync(SourceDocumentRef document, CancellationToken cancellationToken);
}
