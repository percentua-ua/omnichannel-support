using MongoDB.Driver;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Mongo;

namespace SupportHub.DataLayer.Repositories;

internal sealed class KnowledgeDocumentRepository(MongoContext context) : IKnowledgeDocumentRepository
{
    public Task<List<KnowledgeDocument>> ListAsync(CancellationToken cancellationToken) =>
        context.KnowledgeDocuments.Find(FilterDefinition<KnowledgeDocument>.Empty)
            .Project<KnowledgeDocument>(Builders<KnowledgeDocument>.Projection.Exclude(x => x.Content))
            .SortBy(x => x.FileName)
            .ToListAsync(cancellationToken);

    public async Task<KnowledgeDocument?> GetAsync(string id, CancellationToken cancellationToken) =>
        await context.KnowledgeDocuments.Find(x => x.Id == id).FirstOrDefaultAsync(cancellationToken);

    public Task<KnowledgeDocument> UpsertAsync(
        string fileName, string title, string content, int sizeBytes, string contentHash, DateTime now, CancellationToken cancellationToken) =>
        context.KnowledgeDocuments.FindOneAndUpdateAsync(
            Builders<KnowledgeDocument>.Filter.Eq(x => x.FileName, fileName),
            Builders<KnowledgeDocument>.Update
                .SetOnInsert(x => x.CreatedAt, now)
                .Set(x => x.Title, title)
                .Set(x => x.Content, content)
                .Set(x => x.SizeBytes, sizeBytes)
                .Set(x => x.ContentHash, contentHash)
                .Set(x => x.UpdatedAt, now),
            new FindOneAndUpdateOptions<KnowledgeDocument> { IsUpsert = true, ReturnDocument = ReturnDocument.After },
            cancellationToken);

    public async Task<bool> DeleteAsync(string id, CancellationToken cancellationToken) =>
        (await context.KnowledgeDocuments.DeleteOneAsync(x => x.Id == id, cancellationToken)).DeletedCount == 1;
}
