using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SupportHub.Common.Tenancy;
using SupportHub.Core.Ai;
using SupportHub.Core.Http;
using SupportHub.Core.Images;
using SupportHub.Core.Inbox;
using SupportHub.Core.Jobs;
using SupportHub.Core.Knowledge;
using SupportHub.Core.Tenancy;
using SupportHub.DataLayer.Mongo;

namespace SupportHub.Core;

public static class DependencyInjection
{
    /// <summary>
    /// Inbox, AI drafts, knowledge search and sync, and the job queue. Needs the data layer, and an
    /// <see cref="Integrations.IMessageTemplateCatalog"/> plus any <see cref="Integrations.IChannelAdapter"/> and
    /// <see cref="IKnowledgeSource"/> from the integrations. Every setting here is per tenant (<see cref="TenantOptions"/>).
    /// </summary>
    public static IServiceCollection AddCore(this IServiceCollection services, IConfiguration configuration, TenantSettings tenants)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(tenants);
        services.AddSingleton<ITenantContext, TenantContext>();
        // Reads every prompts file once; the job handlers and drafts that use it are built when the host starts.
        services.AddSingleton<PromptCatalog>();
        // First hosted service: catalog and indexes are ready before any worker starts.
        services.AddHostedService<TenantStartup>();

        services.AddSingleton<JobQueue>();
        services.AddHostedService<JobWorker>();

        AddInbox(services, configuration, tenants);
        AddAi(services, configuration, tenants);
        AddKnowledge(services, configuration, tenants);

        return services;
    }

    private static void AddInbox(IServiceCollection services, IConfiguration configuration, TenantSettings tenants)
    {
        services.AddTenantOptions<InboxOptions>(configuration, tenants, InboxOptions.SectionName);
        services.AddSingleton<InboxIngestService>();
        services.AddSingleton<ReplyService>();
        services.AddSingleton<InboxQueries>();
        services.AddSingleton<ConversationDeletionService>();
        services.AddSingleton<IJobHandler, SendReplyJobHandler>();
    }

    private static void AddAi(IServiceCollection services, IConfiguration configuration, TenantSettings tenants)
    {
        services.AddTenantOptions<AnthropicOptions>(configuration, tenants, AnthropicOptions.SectionName);
        services.AddHttpClient<AnthropicClient>()
            .ForSingletonConsumers()
            .AddSlowApiResilienceHandler()
            .PerTenant();
        services.AddOptions<ExchangeRateOptions>().Bind(configuration.GetSection(ExchangeRateOptions.SectionName));
        services.AddHttpClient(nameof(NbuExchangeRates))
            .ForSingletonConsumers()
            .AddStandardResilienceHandler(options =>
            {
                // A draft waits for the rates at most once a day; never let a slow NBU API hold it for long.
                options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(5);
                options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(12);
            });
        // One instance keeps the daily cache (DRF-012).
        services.AddSingleton(sp => ActivatorUtilities.CreateInstance<NbuExchangeRates>(
            sp, sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(NbuExchangeRates))));
        services.AddSingleton<DraftService>();
        services.AddHostedService<DraftWorker>();

        services.AddTenantOptions<ImageOptions>(configuration, tenants, ImageOptions.SectionName);
        services.AddSingleton<IJobHandler, DescribeImageJobHandler>();
    }

    private static void AddKnowledge(IServiceCollection services, IConfiguration configuration, TenantSettings tenants)
    {
        services.AddTenantOptions<EmbeddingsOptions>(configuration, tenants, EmbeddingsOptions.SectionName);
        services.AddTenantOptions<OllamaOptions>(configuration, tenants, OllamaOptions.SectionName);
        services.AddTenantOptions<VoyageOptions>(configuration, tenants, VoyageOptions.SectionName);
        services.AddHttpClient<OllamaClient>().ForSingletonConsumers().AddSlowApiResilienceHandler().PerTenant();
        services.AddHttpClient<VoyageClient>().ForSingletonConsumers().AddSlowApiResilienceHandler().PerTenant();
        services.AddSingleton<IEmbeddingClient, SelectedEmbeddingClient>();
        // The data layer sizes the vector index from the selected embeddings model.
        services.AddSingleton<IVectorIndexSettings>(sp => sp.GetRequiredService<IEmbeddingClient>());

        services.AddSingleton<QueryEmbeddingCache>();
        services.AddSingleton<KnowledgeSearchService>();
        services.AddSingleton<KnowledgeSyncService>();
        services.AddSingleton<KnowledgeSyncTrigger>();
        services.AddSingleton<KnowledgeDocumentService>();
        services.AddSingleton<IKnowledgeSource, UploadedKnowledgeSource>();
        services.AddSingleton<IJobHandler, KnowledgeSyncJobHandler>();
        services.AddHostedService<KnowledgeStartupSync>();
    }
}
