using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;
using SupportHub.DataLayer.Entities;

namespace SupportHub.DataLayer.Mongo;

public sealed class MongoContext
{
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

    public MongoContext(IMongoClient client, IOptions<MongoOptions> options)
    {
        Client = client;
        Database = client.GetDatabase(options.Value.Database);
    }

    public IMongoClient Client { get; }
    public IMongoDatabase Database { get; }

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
