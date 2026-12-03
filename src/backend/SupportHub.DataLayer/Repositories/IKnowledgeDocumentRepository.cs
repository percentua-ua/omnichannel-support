using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Transactions;

namespace SupportHub.DataLayer.Repositories;

public interface IKnowledgeDocumentRepository
{
    /// <summary>All uploaded documents ordered by file name, without their content.</summary>
    Task<List<KnowledgeDocument>> ListAsync(CancellationToken cancellationToken);

    /// <summary>The document with its content.</summary>
    Task<KnowledgeDocument?> GetAsync(string id, CancellationToken cancellationToken);

    /// <summary>Stores the document, replacing the one with the same <see cref="KnowledgeDocument.FileName"/>.</summary>
    /// <returns>The stored document, with its id.</returns>
    Task<KnowledgeDocument> UpsertAsync(
        string fileName, string title, string content, int sizeBytes, string contentHash, DateTime now, IDbSession? session, CancellationToken cancellationToken);

    /// <returns>False when the document does not exist.</returns>
    Task<bool> DeleteAsync(string id, CancellationToken cancellationToken);
}
