using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Options;
using SupportHub.Common.Enums;
using SupportHub.Common.Tenancy;
using SupportHub.Core;
using SupportHub.Core.Inbox;
using SupportHub.Core.Integrations;
using SupportHub.Core.Tenancy;
using SupportHub.DataLayer;
using SupportHub.Integrations;
using SupportHub.Integrations.Meta;
using SupportHub.Integrations.Telegram;
using SupportHub.Integrations.WhatsApp;
using Telegram.Bot;

namespace SupportHub.UnitTests;

public sealed class TenantOptionsTests
{
    private static ServiceProvider Build(Dictionary<string, string?> tenantSettings)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Mongo:ConnectionString"] = "mongodb://localhost:1",
            ["Tenants:perfume:Name"] = "Aroma Lane",
            ["Tenants:perfume:Mongo:Database"] = "supporthub_perfume",
            ["Tenants:bags:Name"] = "Mira Bags",
            ["Tenants:bags:Mongo:Database"] = "supporthub_bags"
        };
        foreach (var (key, value) in tenantSettings)
        {
            settings[key] = value;
        }
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var tenants = TenantSettings.Load(configuration, AppContext.BaseDirectory);
        return new ServiceCollection().AddLogging()
            .AddSingleton<IHostEnvironment>(new HostingEnvironment { ContentRootPath = AppContext.BaseDirectory })
            .AddDataLayer(configuration)
            .AddCore(configuration, tenants)
            .AddIntegrations(configuration, tenants)
            .BuildServiceProvider();
    }

    private static T For<T>(ServiceProvider services, string tenantId, Func<T> read)
    {
        using (services.GetRequiredService<ITenantContext>().Enter(services.GetRequiredService<TenantSettings>().Find(tenantId)!))
        {
            return read();
        }
    }

    [Fact]
    [Trait("Req", "TEN-009")]
    public void Each_tenant_reads_only_its_own_settings()
    {
        using var services = Build(new()
        {
            ["Tenants:bags:Inbox:DraftDebounce"] = "00:00:10",
            ["Inbox:DraftDebounce"] = "00:00:20"
        });
        var inbox = services.GetRequiredService<IOptions<InboxOptions>>();

        Assert.Equal(TimeSpan.FromSeconds(10), For(services, "bags", () => inbox.Value.DraftDebounce));
        Assert.Equal(new InboxOptions().DraftDebounce, For(services, "perfume", () => inbox.Value.DraftDebounce));
        Assert.Throws<InvalidOperationException>(() => inbox.Value);
    }

    [Fact]
    [Trait("Req", "TEN-009")]
    public void An_incomplete_channel_section_fails_validation_naming_the_tenant()
    {
        using var services = Build(new() { ["Tenants:bags:WhatsApp:AccessToken"] = "INVENTED-ACCESS-TOKEN" });

        var error = Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<IOptionsMonitor<WhatsAppOptions>>().Get("bags"));

        Assert.Contains("Tenants:bags:WhatsApp", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("INVENTED-ACCESS-TOKEN", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "TEN-009")]
    [Trait("Req", "CHN-015")]
    public void A_bot_token_alone_is_a_complete_telegram_section_and_a_left_over_webhook_secret_is_ignored()
    {
        using var services = Build(new()
        {
            ["Tenants:bags:Telegram:BotToken"] = "123456:INVENTED",
            ["Tenants:bags:Telegram:WebhookSecret"] = "not a valid secret!"
        });

        var telegram = services.GetRequiredService<IOptionsMonitor<TelegramOptions>>().Get("bags");

        Assert.Equal(64, telegram.WebhookSecret.Length);
    }

    [Theory]
    [Trait("Req", "TEN-009")]
    [InlineData("Instagram:AccessToken", "Instagram:AccountId")]
    [InlineData("WhatsApp:AccessToken", "WhatsApp:PhoneNumberId", "WhatsApp:BusinessAccountId")]
    public void A_meta_channel_without_the_meta_app_settings_fails_validation(params string[] channelKeys)
    {
        var settings = channelKeys.ToDictionary(key => $"Tenants:bags:{key}", key => (string?)$"invented-{key.Length}");
        settings["Tenants:bags:Meta:VerifyToken"] = "invented-verify";
        using var services = Build(settings);
        var meta = services.GetRequiredService<IOptionsMonitor<MetaOptions>>();

        var error = Assert.Throws<OptionsValidationException>(() => meta.Get("bags"));

        Assert.Contains("Tenants:bags:Meta", error.Message, StringComparison.Ordinal);
        Assert.Equal("", meta.Get("perfume").AppSecret);
    }

    [Fact]
    [Trait("Req", "TEN-042")]
    public void The_telegram_bot_client_uses_the_current_tenants_token()
    {
        using var services = Build(new()
        {
            ["Tenants:perfume:Telegram:BotToken"] = "111111:INVENTED",
            ["Tenants:bags:Telegram:BotToken"] = "222222:INVENTED"
        });
        var bot = services.GetRequiredService<Func<ITelegramBotClient>>();

        Assert.Equal(111111, For(services, "perfume", () => bot().BotId));
        Assert.Equal(222222, For(services, "bags", () => bot().BotId));
    }

    [Fact]
    [Trait("Req", "TEN-040")]
    public void A_channel_is_enabled_only_for_the_tenant_that_configured_it()
    {
        using var services = Build(new()
        {
            ["Tenants:bags:Telegram:BotToken"] = "123456:INVENTED"
        });
        var telegram = services.GetServices<IChannelAdapter>().Single(a => a.Channel == ChannelType.Telegram);

        Assert.True(For(services, "bags", () => telegram.IsEnabled));
        Assert.False(For(services, "perfume", () => telegram.IsEnabled));
    }
}
