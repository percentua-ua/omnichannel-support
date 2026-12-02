using System.Runtime.CompilerServices;
using SupportHub.Common.Tenancy;
using SupportHub.DataLayer.Repositories;

namespace SupportHub.Core.Knowledge;

/// <summary>
/// Markdown files uploaded through the API or admin UI (stored in <c>knowledge_documents</c>). Always registered;
/// with no uploads it simply lists nothing.
/// </summary>
internal sealed class UploadedKnowledgeSource(IKnowledgeDocumentRepository documents, ITenantContext tenantContext) : IKnowledgeSource
{
    public const string SourceName = "uploads";

    public string Name => SourceName;

    public async IAsyncEnumerable<SourceDocumentRef> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.Current.Id;
        foreach (var document in await documents.ListAsync(cancellationToken))
        {
            // Citations link to the file itself, served by the API next to the admin UI.
            yield return new SourceDocumentRef(
                document.Id, document.ContentHash, document.Title, $"/api/t/{tenantId}/knowledge/documents/{document.Id}/content", SourceName);
        }
    }

    public async Task<IReadOnlyList<DocumentSection>> LoadSectionsAsync(SourceDocumentRef document, CancellationToken cancellationToken)
    {
        var stored = await documents.GetAsync(document.Id, cancellationToken)
                     ?? throw new InvalidOperationException($"Uploaded document {document.Id} was deleted during the sync");
        return MarkdownSectionParser.Parse(stored.Content).Sections;
    }
}
