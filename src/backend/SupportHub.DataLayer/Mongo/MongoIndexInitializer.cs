using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using MongoDB.Driver;
using SupportHub.DataLayer.Entities;

namespace SupportHub.DataLayer.Mongo;

/// <summary>
/// Creates regular and search indexes in the current tenant's database; run for every tenant at startup.
/// All operations are idempotent.
/// </summary>
public sealed class MongoIndexInitializer(
    MongoContext context,
    IVectorIndexSettings vectors,
    ILogger<MongoIndexInitializer> logger)
{
    public async Task CreateAsync(CancellationToken cancellationToken)
    {
        await CreateRegularIndexesAsync(cancellationToken);
        await CreateSearchIndexesAsync(cancellationToken);
    }

    private async Task CreateRegularIndexesAsync(CancellationToken ct)
    {
        await context.Contacts.Indexes.CreateOneAsync(new CreateIndexModel<Contact>(
            Builders<Contact>.IndexKeys.Ascending("identities.channel").Ascending("identities.externalId"),
            new CreateIndexOptions { Unique = true, Name = "identity_unique" }), cancellationToken: ct);

        await context.Conversations.Indexes.CreateManyAsync(
        [
            new CreateIndexModel<Conversation>(
                Builders<Conversation>.IndexKeys.Ascending(x => x.Channel).Ascending(x => x.ExternalChatId),
                new CreateIndexOptions { Unique = true, Name = "chat_unique" }),
            new CreateIndexModel<Conversation>(
                Builders<Conversation>.IndexKeys.Ascending(x => x.Status).Descending(x => x.LastMessageAt),
                new CreateIndexOptions { Name = "status_lastMessageAt" }),
            new CreateIndexModel<Conversation>(
                Builders<Conversation>.IndexKeys.Descending(x => x.LastMessageAt),
                new CreateIndexOptions { Name = "lastMessageAt" }),
            new CreateIndexModel<Conversation>(
                Builders<Conversation>.IndexKeys.Ascending(x => x.DraftDueAt),
                new CreateIndexOptions { Name = "draftDueAt" }),
            // Conversation deletion (INB-030) checks whether the contact has another conversation.
            new CreateIndexModel<Conversation>(
                Builders<Conversation>.IndexKeys.Ascending(x => x.ContactId),
                new CreateIndexOptions { Name = "contactId" })
        ], ct);

        await context.Messages.Indexes.CreateManyAsync(
        [
            new CreateIndexModel<Message>(
                Builders<Message>.IndexKeys.Ascending(x => x.Channel).Ascending(x => x.ExternalId),
                new CreateIndexOptions<Message>
                {
                    Unique = true,
                    Name = "external_unique",
                    PartialFilterExpression = new BsonDocument("externalId", new BsonDocument("$type", "string"))
                }),
            new CreateIndexModel<Message>(
                Builders<Message>.IndexKeys.Ascending(x => x.ConversationId).Descending(x => x.SentAt),
                new CreateIndexOptions { Name = "conversation_sentAt" })
        ], ct);

        await context.RawEvents.Indexes.CreateOneAsync(new CreateIndexModel<BsonDocument>(
            Builders<BsonDocument>.IndexKeys.Ascending("receivedAt"),
            new CreateIndexOptions { Name = "ttl_receivedAt", ExpireAfter = TimeSpan.FromDays(90) }), cancellationToken: ct);

        await context.Drafts.Indexes.CreateOneAsync(new CreateIndexModel<Draft>(
            Builders<Draft>.IndexKeys.Ascending(x => x.ConversationId).Descending(x => x.CreatedAt),
            new CreateIndexOptions { Name = "conversation_createdAt" }), cancellationToken: ct);

        await context.Jobs.Indexes.CreateManyAsync(
        [
            new CreateIndexModel<Job>(
                Builders<Job>.IndexKeys.Ascending(x => x.Status).Ascending(x => x.RunAt),
                new CreateIndexOptions { Name = "status_runAt" }),
            new CreateIndexModel<Job>(
                Builders<Job>.IndexKeys.Ascending(x => x.CompletedAt),
                new CreateIndexOptions { Name = "ttl_completedAt", ExpireAfter = TimeSpan.FromDays(7) }),
            // Conversation deletion (INB-030). Not partial: the planner can't prove that an equality match implies a
            // $type filter, and the TTL above keeps the collection small anyway.
            new CreateIndexModel<Job>(
                Builders<Job>.IndexKeys.Ascending(x => x.ConversationId),
                new CreateIndexOptions { Name = "conversationId" })
        ], ct);

        await context.KnowledgeChunks.Indexes.CreateOneAsync(new CreateIndexModel<KnowledgeChunk>(
            Builders<KnowledgeChunk>.IndexKeys.Ascending(x => x.Source).Ascending(x => x.SourceId),
            new CreateIndexOptions { Name = "source_sourceId" }), cancellationToken: ct);

        await context.KnowledgeDocuments.Indexes.CreateOneAsync(new CreateIndexModel<KnowledgeDocument>(
            Builders<KnowledgeDocument>.IndexKeys.Ascending(x => x.FileName),
            new CreateIndexOptions { Unique = true, Name = "fileName_unique" }), cancellationToken: ct);

        await context.EmbeddingCache.Indexes.CreateOneAsync(new CreateIndexModel<BsonDocument>(
            Builders<BsonDocument>.IndexKeys.Ascending("createdAt"),
            new CreateIndexOptions { Name = "ttl_createdAt", ExpireAfter = TimeSpan.FromDays(30) }), cancellationToken: ct);

        // Each image carries its own expiry (IMG-040), so a retention change needs no index rebuild.
        await context.AttachmentImages.Indexes.CreateManyAsync(
        [
            new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys.Ascending("expireAt"),
                new CreateIndexOptions { Name = "ttl_expireAt", ExpireAfter = TimeSpan.Zero }),
            // Conversation deletion (INB-030) removes the images of its messages.
            new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys.Ascending("messageId"),
                new CreateIndexOptions { Name = "messageId" })
        ], ct);
    }

    private async Task CreateSearchIndexesAsync(CancellationToken ct)
    {
        try
        {
            // Search index commands fail on collections that don't exist yet.
            var existingCollections = await (await context.Database.ListCollectionNamesAsync(cancellationToken: ct)).ToListAsync(ct);
            if (!existingCollections.Contains(MongoContext.Collections.KnowledgeChunks))
            {
                await context.Database.CreateCollectionAsync(MongoContext.Collections.KnowledgeChunks, cancellationToken: ct);
            }

            var existing = await (await context.KnowledgeChunks.SearchIndexes.ListAsync(cancellationToken: ct)).ToListAsync(ct);
            var names = existing.Select(index => index["name"].AsString).ToHashSet();

            var vectorIndex = existing.FirstOrDefault(index => index["name"].AsString == SearchIndexes.KnowledgeVector);
            if (vectorIndex is null)
            {
                await context.KnowledgeChunks.SearchIndexes.CreateOneAsync(new CreateSearchIndexModel(
                    SearchIndexes.KnowledgeVector,
                    SearchIndexType.VectorSearch,
                    SearchIndexes.KnowledgeVectorDefinition(vectors.Dimensions)), ct);
                logger.LogInformation("Created vector search index {Index}", SearchIndexes.KnowledgeVector);
            }
            else if (SearchIndexes.VectorIndexNeedsUpdate(vectorIndex, vectors.Dimensions))
            {
                await context.KnowledgeChunks.SearchIndexes.UpdateAsync(
                    SearchIndexes.KnowledgeVector, SearchIndexes.KnowledgeVectorDefinition(vectors.Dimensions), ct);
                logger.LogWarning(
                    "Updated vector search index {Index} to {Dimensions} dimensions for model {Model}; chunks are re-embedded on the next sync",
                    SearchIndexes.KnowledgeVector, vectors.Dimensions, vectors.Model);
            }

            if (!names.Contains(SearchIndexes.KnowledgeText))
            {
                await context.KnowledgeChunks.SearchIndexes.CreateOneAsync(new CreateSearchIndexModel(
                    SearchIndexes.KnowledgeText,
                    SearchIndexType.Search,
                    SearchIndexes.KnowledgeTextDefinition()), ct);
                logger.LogInformation("Created text search index {Index}", SearchIndexes.KnowledgeText);
            }
        }
        catch (MongoCommandException ex)
        {
            logger.LogWarning(ex,
                "Could not create search indexes. MongoDB must run with mongot (Community 8.3+ with search, atlas-local or Atlas); knowledge search is unavailable until then");
        }
    }
}
