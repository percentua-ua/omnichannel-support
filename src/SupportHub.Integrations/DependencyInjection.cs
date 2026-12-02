using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SupportHub.Common.Enums;
using SupportHub.Common.Extensions;
using SupportHub.Core.Http;
using SupportHub.Core.Integrations;
using SupportHub.Core.Knowledge;
using SupportHub.Integrations.Confluence;
using SupportHub.Integrations.Instagram;
using SupportHub.Integrations.Markdown;
using SupportHub.Integrations.Media;
using SupportHub.Integrations.Meta;
using SupportHub.Integrations.Simulator;
using SupportHub.Integrations.Telegram;
using SupportHub.Integrations.Viber;
using SupportHub.Integrations.WhatsApp;
using Telegram.Bot;

namespace SupportHub.Integrations;

public static class DependencyInjection
{
    /// <summary>Sent by the media download client; see <see cref="AddMediaHttpClient"/>.</summary>
    internal const string MediaUserAgent = "SupportHub/1.0";

    /// <summary>
    /// Messaging channels and knowledge sources. Each one registers its adapter only when configured (NFR-005).
    /// </summary>
    public static IServiceCollection AddIntegrations(this IServiceCollection services, IConfiguration configuration)
    {
        AddMediaHttpClient(services);
        AddTelegram(services, configuration);
        AddMeta(services, configuration);
        AddWhatsApp(services, configuration);
        AddInstagram(services, configuration);
        AddViber(services, configuration);
        AddSimulator(services, configuration);
        AddConfluence(services, configuration);
        AddMarkdown(services, configuration);

        return services;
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
        services.AddSingleton<IMediaDownloader, TelegramMediaDownloader>();
        services.AddHostedService<TelegramWebhookRegistrar>();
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
        services.AddSingleton<IMessageTemplateCatalog, WhatsAppTemplateCatalog>();
        services.AddSingleton<WhatsAppWebhookProcessor>();

        if (section.Get<WhatsAppOptions>()?.IsEnabled ?? false)
        {
            services.AddSingleton<IChannelAdapter, WhatsAppChannelAdapter>();
            services.AddSingleton<IMediaDownloader, WhatsAppMediaDownloader>();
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
            AddUrlMediaDownloader(services, ChannelType.Instagram);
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
            AddUrlMediaDownloader(services, ChannelType.Viber);
            services.AddHostedService<ViberWebhookRegistrar>();
        }
    }

    /// <summary>
    /// Instagram and Viber webhooks carry plain CDN URLs; one shared client without credentials fetches them. It needs a
    /// User-Agent: without one Meta's CDN (lookaside.fbsbx.com) answers 200 with an HTML page instead of the image.
    /// </summary>
    private static void AddMediaHttpClient(IServiceCollection services) =>
        services.AddHttpClient(UrlMediaDownloader.HttpClientName, client => client.DefaultRequestHeaders.UserAgent.ParseAdd(MediaUserAgent))
            .ForSingletonConsumers()
            .AddStandardResilienceHandler();

    private static void AddUrlMediaDownloader(IServiceCollection services, ChannelType channel) =>
        services.AddSingleton<IMediaDownloader>(sp => new UrlMediaDownloader(
            channel, sp.GetRequiredService<IHttpClientFactory>().CreateClient(UrlMediaDownloader.HttpClientName)));

    private static void AddSimulator(IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(SimulatorOptions.SectionName);
        services.Configure<SimulatorOptions>(section);
        if (section.Get<SimulatorOptions>()?.Enabled ?? false)
        {
            services.AddSingleton<IChannelAdapter, SimulatorChannelAdapter>();
        }
    }

    private static void AddConfluence(IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(ConfluenceOptions.SectionName);
        services.Configure<ConfluenceOptions>(section);
        if (!(section.Get<ConfluenceOptions>()?.IsEnabled ?? false))
        {
            return;
        }

        services.AddHttpClient<IKnowledgeSource, ConfluenceKnowledgeSource>((sp, http) =>
            {
                var settings = sp.GetRequiredService<IOptions<ConfluenceOptions>>().Value;
                var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{settings.Email}:{settings.ApiToken}"));
                http.BaseAddress = new Uri(settings.BaseUrl.WithTrailingSlash());
                http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", credentials);
                http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            })
            .ForSingletonConsumers()
            .AddStandardResilienceHandler();
    }

    private static void AddMarkdown(IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(MarkdownKnowledgeOptions.SectionName);
        services.Configure<MarkdownKnowledgeOptions>(section);
        if (section.Get<MarkdownKnowledgeOptions>()?.IsEnabled ?? false)
        {
            services.AddSingleton<IKnowledgeSource, MarkdownFolderKnowledgeSource>();
        }
    }
}
