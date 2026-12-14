using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using SupportHub.Common.Observability;
using SupportHub.DataLayer.Mongo;
using SupportHub.DataLayer.Repositories;
using SupportHub.DataLayer.Tenancy;
using SupportHub.DataLayer.Transactions;

namespace SupportHub.DataLayer;

public static class DependencyInjection
{
    /// <summary>
    /// MongoDB client, repositories, transactions, the index initializer and the tenant catalog. Needs an
    /// <see cref="IVectorIndexSettings"/> and an <see cref="Common.Tenancy.ITenantContext"/>, registered by the core.
    /// </summary>
    public static IServiceCollection AddDataLayer(this IServiceCollection services, IConfiguration configuration)
    {
        MongoMappings.Register();
        services.AddOptions<MongoOptions>()
            .Bind(configuration.GetSection(MongoOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<MongoMetrics>();
        services.AddSingleton<IMongoClient>(sp => MongoClientFactory.Create(
            sp.GetRequiredService<IOptions<MongoOptions>>().Value.ConnectionString, sp.GetRequiredService<MongoMetrics>()));
        services.AddHealthChecks()
            .AddCheck<MongoHealthCheck>(MongoHealthCheck.Name, tags: [HealthCheckTags.Ready], timeout: MongoHealthCheck.Timeout);
        services.AddSingleton<MongoContext>();
        services.AddSingleton<IUnitOfWork, MongoUnitOfWork>();
        services.AddSingleton<MongoIndexInitializer>();
        services.AddSingleton<TenantCatalog>();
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

        // Sign-in sessions: a shared database, not a tenant one (AUTH-004).
        services.AddOptions<AuthStoreOptions>().Bind(configuration.GetSection(AuthStoreOptions.SectionName));
        services.AddSingleton<IAuthSessionRepository, AuthSessionRepository>();

        return services;
    }
}
