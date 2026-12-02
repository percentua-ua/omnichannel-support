using MongoDB.Bson;
using MongoDB.Driver;
using SupportHub.Common.Tenancy;
using SupportHub.DataLayer.Entities;

namespace SupportHub.DataLayer.Mongo;

/// <summary>
/// Collections of the current tenant's database: <see cref="Database"/> is resolved from
/// <see cref="ITenantContext.Current"/> on every access, so it throws when no tenant is set.
/// </summary>
public sealed class MongoContext(IMongoClient client, ITenantContext tenantContext)
{
    /// <summary>The shared catalog database; the only database besides the tenant databases.</summary>
    public const string SystemDatabase = "supporthub_system";

    public static class Collections
    {
        public const string Contacts = "contacts";
        public const string Conversations = "conversations";
        public const string Messages = "messages";
        public const string RawEvents = "raw_events";
        public const string Drafts = "drafts";
        public const string KnowledgeChunks = "knowledge_chunks";
        public const string Jobs = "jobs";
        public const string Locks = "locks";
        public const string SyncStates = "sync_state";
        public const string EmbeddingCache = "embedding_cache";
        public const string KnowledgeDocuments = "knowledge_documents";
        public const string AttachmentImages = "attachment_images";
    }

    public IMongoClient Client => client;
    public IMongoDatabase Database => client.GetDatabase(tenantContext.Current.Database);

    /// <summary>Used only by <see cref="Tenancy.TenantCatalog"/>.</summary>
    public IMongoDatabase System => client.GetDatabase(SystemDatabase);

    public IMongoCollection<Contact> Contacts => Database.GetCollection<Contact>(Collections.Contacts);
    public IMongoCollection<Conversation> Conversations => Database.GetCollection<Conversation>(Collections.Conversations);
    public IMongoCollection<Message> Messages => Database.GetCollection<Message>(Collections.Messages);
    public IMongoCollection<BsonDocument> RawEvents => Database.GetCollection<BsonDocument>(Collections.RawEvents);
    public IMongoCollection<Draft> Drafts => Database.GetCollection<Draft>(Collections.Drafts);
    public IMongoCollection<KnowledgeChunk> KnowledgeChunks => Database.GetCollection<KnowledgeChunk>(Collections.KnowledgeChunks);
    public IMongoCollection<Job> Jobs => Database.GetCollection<Job>(Collections.Jobs);
    public IMongoCollection<BsonDocument> Locks => Database.GetCollection<BsonDocument>(Collections.Locks);
    public IMongoCollection<SyncState> SyncStates => Database.GetCollection<SyncState>(Collections.SyncStates);
    public IMongoCollection<BsonDocument> EmbeddingCache => Database.GetCollection<BsonDocument>(Collections.EmbeddingCache);
    public IMongoCollection<KnowledgeDocument> KnowledgeDocuments => Database.GetCollection<KnowledgeDocument>(Collections.KnowledgeDocuments);
    public IMongoCollection<BsonDocument> AttachmentImages => Database.GetCollection<BsonDocument>(Collections.AttachmentImages);

    /// <summary>Runs <paramref name="work"/> in a transaction; retries transient errors as the driver recommends.</summary>
    public async Task<T> InTransactionAsync<T>(Func<IClientSessionHandle, CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        using var session = await Client.StartSessionAsync(cancellationToken: cancellationToken);
        return await session.WithTransactionAsync(work, cancellationToken: cancellationToken);
    }
}
