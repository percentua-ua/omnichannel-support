using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using SupportHub.Core.Channels;
using SupportHub.Core.Knowledge;
using SupportHub.Infrastructure.Ai;
using SupportHub.Infrastructure.Channels.Instagram;
using SupportHub.Infrastructure.Channels.Meta;
using SupportHub.Infrastructure.Channels.Simulator;
using SupportHub.Infrastructure.Channels.Telegram;
using SupportHub.Infrastructure.Channels.Viber;
using SupportHub.Infrastructure.Channels.WhatsApp;
using SupportHub.Infrastructure.Coordination;
using SupportHub.Infrastructure.Inbox;
using SupportHub.Infrastructure.Jobs;
using SupportHub.Infrastructure.Knowledge;
using SupportHub.Infrastructure.Knowledge.Confluence;
using SupportHub.Infrastructure.Knowledge.Markdown;
using SupportHub.Infrastructure.Mongo;
using Telegram.Bot;

namespace SupportHub.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddSupportHub(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(TimeProvider.System);

        AddMongo(services, configuration);
        AddJobs(services);
        AddInbox(services, configuration);
        AddTelegram(services, configuration);
        AddMeta(services, configuration);
        AddWhatsApp(services, configuration);
        AddInstagram(services, configuration);
        AddViber(services, configuration);
        AddSimulator(services, configuration);
        AddAi(services, configuration);
        AddKnowledge(services, configuration);

        return services;
    }

    private static void AddMongo(IServiceCollection services, IConfiguration configuration)
    {
        MongoMappings.Register();
        services.AddOptions<MongoOptions>()
            .Bind(configuration.GetSection(MongoOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<IMongoClient>(sp => new MongoClient(sp.GetRequiredService<IOptions<MongoOptions>>().Value.ConnectionString));
        services.AddSingleton<MongoContext>();
        services.AddSingleton<LeaseStore>();
        services.AddHostedService<MongoIndexInitializer>();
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

    private static void AddTelegram(IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(TelegramOptions.SectionName);
        services.Configure<TelegramOptions>(section);
        services.AddSingleton<TelegramUpdateProcessor>();

        if (!(section.Get<TelegramOptions>()?.IsEnabled ?? false))
        {
            return;
        }

        services.AddHttpClient(nameof(TelegramBotClient))
            .ForSingletonConsumers()
            .AddTypedClient<ITelegramBotClient>((http, sp) =>
                new TelegramBotClient(new TelegramBotClientOptions(sp.GetRequiredService<IOptions<TelegramOptions>>().Value.BotToken), http));
        services.AddSingleton<IChannelAdapter, TelegramChannelAdapter>();
        services.AddHostedService<TelegramWebhookRegistrar>();
        services.AddHostedService<TelegramPollingService>();
    }

    private static void AddMeta(IServiceCollection services, IConfiguration configuration) =>
        services.Configure<MetaOptions>(configuration.GetSection(MetaOptions.SectionName));

    private static string GraphUrl(IServiceProvider sp, string host) =>
        $"https://{host}/{sp.GetRequiredService<IOptions<MetaOptions>>().Value.GraphApiVersion}/";

    private static void AddWhatsApp(IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(WhatsAppOptions.SectionName);
        services.Configure<WhatsAppOptions>(section);
        services.AddHttpClient<WhatsAppClient>((sp, http) =>
            {
                http.BaseAddress = new Uri(GraphUrl(sp, "graph.facebook.com"));
                http.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Bearer", sp.GetRequiredService<IOptions<WhatsAppOptions>>().Value.AccessToken);
            })
            .ForSingletonConsumers();
        // Always registered: replies ask it for templates, and it returns none when WhatsApp is off.
        services.AddSingleton<WhatsAppTemplateCatalog>();
        services.AddSingleton<WhatsAppWebhookProcessor>();

        if (section.Get<WhatsAppOptions>()?.IsEnabled ?? false)
        {
            services.AddSingleton<IChannelAdapter, WhatsAppChannelAdapter>();
        }
    }

    private static void AddInstagram(IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(InstagramOptions.SectionName);
        services.Configure<InstagramOptions>(section);
        services.AddSingleton<InstagramWebhookProcessor>();
        services.AddSingleton<InstagramProfiles>();
        services.AddHttpClient<InstagramClient>((sp, http) =>
            {
                var settings = sp.GetRequiredService<IOptions<InstagramOptions>>().Value;
                http.BaseAddress = new Uri(GraphUrl(sp, settings.ResolvedGraphHost));
                http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", settings.AccessToken);
            })
            .ForSingletonConsumers();

        if (section.Get<InstagramOptions>()?.IsEnabled ?? false)
        {
            services.AddSingleton<IChannelAdapter, InstagramChannelAdapter>();
        }
    }

    private static void AddViber(IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(ViberOptions.SectionName);
        services.Configure<ViberOptions>(section);
        services.AddSingleton<ViberWebhookProcessor>();
        services.AddHttpClient<ViberClient>((sp, http) =>
            {
                http.BaseAddress = new Uri("https://chatapi.viber.com/pa/");
                http.DefaultRequestHeaders.Add("X-Viber-Auth-Token", sp.GetRequiredService<IOptions<ViberOptions>>().Value.AuthToken);
            })
            .ForSingletonConsumers();

        if (section.Get<ViberOptions>()?.IsEnabled ?? false)
        {
            services.AddSingleton<IChannelAdapter, ViberChannelAdapter>();
            services.AddHostedService<ViberWebhookRegistrar>();
        }
    }

    private static void AddSimulator(IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(SimulatorOptions.SectionName);
        services.Configure<SimulatorOptions>(section);
        if (section.Get<SimulatorOptions>()?.Enabled ?? false)
        {
            services.AddSingleton<IChannelAdapter, SimulatorChannelAdapter>();
        }
    }

    private static void AddAi(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<AnthropicOptions>(configuration.GetSection(AnthropicOptions.SectionName));
        services.AddHttpClient<AnthropicClient>((sp, http) =>
            {
                var settings = sp.GetRequiredService<IOptions<AnthropicOptions>>().Value;
                http.BaseAddress = new Uri(EnsureTrailingSlash(settings.BaseUrl));
                http.DefaultRequestHeaders.Add("x-api-key", settings.ApiKey);
                http.DefaultRequestHeaders.Add("anthropic-version", settings.ApiVersion);
            })
            .ForSingletonConsumers()
            .AddStandardResilienceHandler(ConfigureSlowApi);
        services.AddSingleton<DraftService>();
        services.AddHostedService<DraftWorker>();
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
                    http.BaseAddress = new Uri(EnsureTrailingSlash(settings.BaseUrl));
                }
            })
            .ForSingletonConsumers()
            .AddStandardResilienceHandler(ConfigureSlowApi);
        services.AddSingleton<IEmbeddingClient>(sp =>
            sp.GetRequiredService<IOptions<EmbeddingsOptions>>().Value.Provider == EmbeddingProvider.Ollama
                ? sp.GetRequiredService<OllamaClient>()
                : sp.GetRequiredService<VoyageClient>());

        services.Configure<VoyageOptions>(configuration.GetSection(VoyageOptions.SectionName));
        services.AddHttpClient<VoyageClient>((sp, http) =>
            {
                var settings = sp.GetRequiredService<IOptions<VoyageOptions>>().Value;
                http.BaseAddress = new Uri(EnsureTrailingSlash(settings.BaseUrl));
                http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey);
            })
            .ForSingletonConsumers()
            .AddStandardResilienceHandler(ConfigureSlowApi);

        var confluenceSection = configuration.GetSection(ConfluenceOptions.SectionName);
        services.Configure<ConfluenceOptions>(confluenceSection);
        if (confluenceSection.Get<ConfluenceOptions>()?.IsEnabled ?? false)
        {
            services.AddHttpClient<IKnowledgeSource, ConfluenceKnowledgeSource>((sp, http) =>
                {
                    var settings = sp.GetRequiredService<IOptions<ConfluenceOptions>>().Value;
                    var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{settings.Email}:{settings.ApiToken}"));
                    http.BaseAddress = new Uri(EnsureTrailingSlash(settings.BaseUrl));
                    http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", credentials);
                    http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                })
                .ForSingletonConsumers()
                .AddStandardResilienceHandler();
        }

        var markdownSection = configuration.GetSection(MarkdownKnowledgeOptions.SectionName);
        services.Configure<MarkdownKnowledgeOptions>(markdownSection);
        if (markdownSection.Get<MarkdownKnowledgeOptions>()?.IsEnabled ?? false)
        {
            services.AddSingleton<IKnowledgeSource, MarkdownFolderKnowledgeSource>();
        }

        services.Configure<KnowledgeOptions>(configuration.GetSection(KnowledgeOptions.SectionName));
        services.AddSingleton<QueryEmbeddingCache>();
        services.AddSingleton<KnowledgeSearchService>();
        services.AddSingleton<KnowledgeSyncService>();
        services.AddSingleton<KnowledgeSyncTrigger>();
        services.AddSingleton<IJobHandler, KnowledgeSyncJobHandler>();
        services.AddHostedService<KnowledgeSyncScheduler>();
    }

    /// <summary>LLM and embedding calls can take tens of seconds; the defaults (10s per attempt) are too tight.</summary>
    private static void ConfigureSlowApi(HttpStandardResilienceOptions options)
    {
        options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(90);
        options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(180);
        options.TotalRequestTimeout.Timeout = TimeSpan.FromMinutes(4);
    }

    /// <summary>
    /// Typed clients here are captured by singletons, so the factory never rotates their handler;
    /// recycling pooled connections instead keeps DNS changes visible.
    /// </summary>
    private static IHttpClientBuilder ForSingletonConsumers(this IHttpClientBuilder builder) =>
        builder
            .UseSocketsHttpHandler((handler, _) => handler.PooledConnectionLifetime = TimeSpan.FromMinutes(5))
            .SetHandlerLifetime(Timeout.InfiniteTimeSpan);

    private static string EnsureTrailingSlash(string url) => url.EndsWith('/') ? url : url + "/";
}
