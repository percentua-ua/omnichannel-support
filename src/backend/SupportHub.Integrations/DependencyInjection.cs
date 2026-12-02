using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SupportHub.Common.Enums;
using SupportHub.Core.Http;
using SupportHub.Core.Integrations;
using SupportHub.Core.Knowledge;
using SupportHub.Core.Tenancy;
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
    /// Messaging channels and knowledge sources, configured per tenant: everything is registered, and each adapter,
    /// downloader and source reports through <c>IsEnabled</c> whether the current tenant configured it. Credentials are
    /// read per request from the current tenant's options, never set as client default headers.
    /// </summary>
    public static IServiceCollection AddIntegrations(this IServiceCollection services, IConfiguration configuration, TenantSettings tenants)
    {
        AddMeta(services, configuration, tenants);
        AddMediaHttpClient(services);
        AddTelegram(services, configuration, tenants);
        AddWhatsApp(services, configuration, tenants);
        AddInstagram(services, configuration, tenants);
        AddViber(services, configuration, tenants);

        // A development tool, switched on for the whole app.
        services.Configure<SimulatorOptions>(configuration.GetSection(SimulatorOptions.SectionName));
        services.AddSingleton<IChannelAdapter, SimulatorChannelAdapter>();

        services.AddTenantOptions<ConfluenceOptions>(configuration, tenants, ConfluenceOptions.SectionName,
            o => o.IsEnabled || (string.IsNullOrWhiteSpace(o.Email) && string.IsNullOrWhiteSpace(o.ApiToken)),
            "BaseUrl, Email, ApiToken and SpaceKeys are all required once Email or ApiToken is set");
        services.AddHttpClient<IKnowledgeSource, ConfluenceKnowledgeSource>()
            .ForSingletonConsumers()
            .AddStandardResilienceHandler()
            .PerTenant();

        services.AddTenantOptions<MarkdownKnowledgeOptions>(configuration, tenants, MarkdownKnowledgeOptions.SectionName);
        services.AddSingleton<IKnowledgeSource, MarkdownFolderKnowledgeSource>();

        return services;
    }

    /// <summary>The Meta app signs and verifies the WhatsApp and Instagram webhooks, so a tenant with either channel needs its keys.</summary>
    private static void AddMeta(IServiceCollection services, IConfiguration configuration, TenantSettings tenants)
    {
        services.AddTenantOptions<MetaOptions>(configuration, tenants, MetaOptions.SectionName);
        foreach (var tenant in tenants.All)
        {
            services.AddOptions<MetaOptions>(tenant.Id)
                .Validate<IOptionsMonitor<WhatsAppOptions>, IOptionsMonitor<InstagramOptions>>(
                    (meta, whatsApp, instagram) =>
                        !(whatsApp.Get(tenant.Id).IsEnabled || instagram.Get(tenant.Id).IsEnabled)
                        || (!string.IsNullOrWhiteSpace(meta.AppSecret) && !string.IsNullOrWhiteSpace(meta.VerifyToken)),
                    $"{TenantSettings.SectionName}:{tenant.Id}:{MetaOptions.SectionName}: AppSecret and VerifyToken are required once WhatsApp or Instagram is configured")
                .ValidateOnStart();
        }
    }

    private static void AddTelegram(IServiceCollection services, IConfiguration configuration, TenantSettings tenants)
    {
        services.AddTenantOptions<TelegramOptions>(configuration, tenants, TelegramOptions.SectionName,
            o => !o.IsEnabled || !string.IsNullOrWhiteSpace(o.WebhookSecret), "WebhookSecret is required when BotToken is set");
        services.AddSingleton<TelegramUpdateProcessor>();
        services.AddHttpClient(nameof(TelegramBotClient)).ForSingletonConsumers();
        // The bot client takes its token at construction; it is cheap, so every use builds one for the current tenant.
        services.AddSingleton<Func<ITelegramBotClient>>(sp => () => new TelegramBotClient(
            new TelegramBotClientOptions(sp.GetRequiredService<IOptions<TelegramOptions>>().Value.BotToken),
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(TelegramBotClient))));
        services.AddSingleton<IChannelAdapter, TelegramChannelAdapter>();
        services.AddSingleton<IMediaDownloader, TelegramMediaDownloader>();
        services.AddHostedService<TelegramWebhookRegistrar>();
    }

    private static void AddWhatsApp(IServiceCollection services, IConfiguration configuration, TenantSettings tenants)
    {
        services.AddTenantOptions<WhatsAppOptions>(configuration, tenants, WhatsAppOptions.SectionName,
            o => o.IsEnabled || (string.IsNullOrWhiteSpace(o.AccessToken) && string.IsNullOrWhiteSpace(o.PhoneNumberId) && string.IsNullOrWhiteSpace(o.BusinessAccountId)),
            "AccessToken, PhoneNumberId and BusinessAccountId are all required once one of them is set");
        services.AddHttpClient<WhatsAppClient>().ForSingletonConsumers();
        // Replies ask it for templates; it returns none when WhatsApp is off for the tenant.
        services.AddSingleton<IMessageTemplateCatalog, WhatsAppTemplateCatalog>();
        services.AddSingleton<WhatsAppWebhookProcessor>();
        services.AddSingleton<IChannelAdapter, WhatsAppChannelAdapter>();
        services.AddSingleton<IMediaDownloader, WhatsAppMediaDownloader>();
    }

    private static void AddInstagram(IServiceCollection services, IConfiguration configuration, TenantSettings tenants)
    {
        services.AddTenantOptions<InstagramOptions>(configuration, tenants, InstagramOptions.SectionName,
            o => o.IsEnabled || (string.IsNullOrWhiteSpace(o.AccessToken) && string.IsNullOrWhiteSpace(o.AccountId)),
            "AccessToken and AccountId are both required once one of them is set");
        services.AddSingleton<InstagramWebhookProcessor>();
        services.AddSingleton<InstagramProfiles>();
        services.AddHttpClient<InstagramClient>().ForSingletonConsumers();
        services.AddSingleton<IChannelAdapter, InstagramChannelAdapter>();
        AddUrlMediaDownloader<InstagramOptions>(services, ChannelType.Instagram, options => options.IsEnabled);
    }

    private static void AddViber(IServiceCollection services, IConfiguration configuration, TenantSettings tenants)
    {
        services.AddTenantOptions<ViberOptions>(configuration, tenants, ViberOptions.SectionName);
        services.AddSingleton<ViberWebhookProcessor>();
        services.AddHttpClient<ViberClient>().ForSingletonConsumers();
        services.AddSingleton<IChannelAdapter, ViberChannelAdapter>();
        AddUrlMediaDownloader<ViberOptions>(services, ChannelType.Viber, options => options.IsEnabled);
        services.AddHostedService<ViberWebhookRegistrar>();
    }

    /// <summary>
    /// Instagram and Viber webhooks carry plain CDN URLs; one shared client without credentials fetches them. It needs a
    /// User-Agent: without one Meta's CDN (lookaside.fbsbx.com) answers 200 with an HTML page instead of the image.
    /// </summary>
    private static void AddMediaHttpClient(IServiceCollection services) =>
        services.AddHttpClient(UrlMediaDownloader.HttpClientName, client => client.DefaultRequestHeaders.UserAgent.ParseAdd(MediaUserAgent))
            .ForSingletonConsumers()
            .AddStandardResilienceHandler();

    private static void AddUrlMediaDownloader<TOptions>(IServiceCollection services, ChannelType channel, Func<TOptions, bool> isEnabled)
        where TOptions : class =>
        services.AddSingleton<IMediaDownloader>(sp => new UrlMediaDownloader(
            channel,
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(UrlMediaDownloader.HttpClientName),
            () => isEnabled(sp.GetRequiredService<IOptions<TOptions>>().Value)));
}
