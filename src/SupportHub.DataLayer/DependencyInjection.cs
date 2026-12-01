using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using SupportHub.DataLayer.Mongo;
using SupportHub.DataLayer.Repositories;
using SupportHub.DataLayer.Transactions;

namespace SupportHub.DataLayer;

public static class DependencyInjection
{
    /// <summary>
    /// MongoDB client, repositories, transactions and the index initializer. The initializer needs an
    /// <see cref="IVectorIndexSettings"/>, registered by the core.
    /// </summary>
    public static IServiceCollection AddDataLayer(this IServiceCollection services, IConfiguration configuration)
    {
        MongoMappings.Register();
        services.AddOptions<MongoOptions>()
            .Bind(configuration.GetSection(MongoOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<IMongoClient>(sp => new MongoClient(sp.GetRequiredService<IOptions<MongoOptions>>().Value.ConnectionString));
        services.AddSingleton<MongoContext>();
        services.AddSingleton<IUnitOfWork, MongoUnitOfWork>();
        services.AddHostedService<MongoIndexInitializer>();
        services.AddSingleton<IInboxChangeFeed, MongoInboxChangeFeed>();

        services.AddSingleton<IContactRepository, ContactRepository>();
        services.AddSingleton<IConversationRepository, ConversationRepository>();
        services.AddSingleton<IMessageRepository, MessageRepository>();
        services.AddSingleton<IRawEventRepository, RawEventRepository>();
        services.AddSingleton<IDraftRepository, DraftRepository>();
        services.AddSingleton<IJobRepository, JobRepository>();
        services.AddSingleton<ILockRepository, LockRepository>();
        services.AddSingleton<IKnowledgeChunkRepository, KnowledgeChunkRepository>();
        services.AddSingleton<ISyncStateRepository, SyncStateRepository>();
        services.AddSingleton<IEmbeddingCacheRepository, EmbeddingCacheRepository>();
        services.AddSingleton<IKnowledgeDocumentRepository, KnowledgeDocumentRepository>();
        services.AddSingleton<IAttachmentImageRepository, AttachmentImageRepository>();

        return services;
    }
}
