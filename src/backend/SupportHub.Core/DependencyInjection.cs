using System.Net.Http.Headers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SupportHub.Common.Enums;
using SupportHub.Common.Extensions;
using SupportHub.Core.Ai;
using SupportHub.Core.Http;
using SupportHub.Core.Images;
using SupportHub.Core.Inbox;
using SupportHub.Core.Jobs;
using SupportHub.Core.Knowledge;
using SupportHub.DataLayer.Mongo;

namespace SupportHub.Core;

public static class DependencyInjection
{
    /// <summary>
    /// Inbox, AI drafts, knowledge search and sync, and the job queue. Needs the data layer, and an
    /// <see cref="Integrations.IMessageTemplateCatalog"/> plus any <see cref="Integrations.IChannelAdapter"/> and
    /// <see cref="IKnowledgeSource"/> from the integrations.
    /// </summary>
    public static IServiceCollection AddCore(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(TimeProvider.System);

        AddJobs(services);
        AddInbox(services, configuration);
        AddAi(services, configuration);
        AddKnowledge(services, configuration);

        return services;
    }

    private static void AddJobs(IServiceCollection services)
    {
        services.AddSingleton<JobQueue>();
        services.AddHostedService<JobWorker>();
    }

    private static void AddInbox(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<InboxOptions>(configuration.GetSection(InboxOptions.SectionName));
        services.AddSingleton<InboxIngestService>();
        services.AddSingleton<ReplyService>();
        services.AddSingleton<InboxQueries>();
        services.AddSingleton<IJobHandler, SendReplyJobHandler>();
    }

    private static void AddAi(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<AnthropicOptions>(configuration.GetSection(AnthropicOptions.SectionName));
        services.AddHttpClient<AnthropicClient>((sp, http) =>
            {
                var settings = sp.GetRequiredService<IOptions<AnthropicOptions>>().Value;
                http.BaseAddress = new Uri(settings.BaseUrl.WithTrailingSlash());
                http.DefaultRequestHeaders.Add("x-api-key", settings.ApiKey);
                http.DefaultRequestHeaders.Add("anthropic-version", settings.ApiVersion);
            })
            .ForSingletonConsumers()
            .AddSlowApiResilienceHandler();
        services.AddSingleton<DraftService>();
        services.AddHostedService<DraftWorker>();

        services.Configure<ImageOptions>(configuration.GetSection(ImageOptions.SectionName));
        services.AddSingleton<IJobHandler, DescribeImageJobHandler>();
    }

    private static void AddKnowledge(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<EmbeddingsOptions>(configuration.GetSection(EmbeddingsOptions.SectionName));
        services.Configure<OllamaOptions>(configuration.GetSection(OllamaOptions.SectionName));
        services.AddHttpClient<OllamaClient>((sp, http) =>
            {
                var settings = sp.GetRequiredService<IOptions<OllamaOptions>>().Value;
                if (settings.IsEnabled)
                {
                    http.BaseAddress = new Uri(settings.BaseUrl.WithTrailingSlash());
                }
            })
            .ForSingletonConsumers()
            .AddSlowApiResilienceHandler();
        services.AddSingleton<IEmbeddingClient>(sp =>
            sp.GetRequiredService<IOptions<EmbeddingsOptions>>().Value.Provider == EmbeddingProvider.Ollama
                ? sp.GetRequiredService<OllamaClient>()
                : sp.GetRequiredService<VoyageClient>());
        // The data layer sizes the vector index from the selected embeddings model.
        services.AddSingleton<IVectorIndexSettings>(sp => sp.GetRequiredService<IEmbeddingClient>());

        services.Configure<VoyageOptions>(configuration.GetSection(VoyageOptions.SectionName));
        services.AddHttpClient<VoyageClient>((sp, http) =>
            {
                var settings = sp.GetRequiredService<IOptions<VoyageOptions>>().Value;
                http.BaseAddress = new Uri(settings.BaseUrl.WithTrailingSlash());
                http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey);
            })
            .ForSingletonConsumers()
            .AddSlowApiResilienceHandler();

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
