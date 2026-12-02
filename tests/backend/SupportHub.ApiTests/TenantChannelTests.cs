using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using SupportHub.Common.Dtos;
using SupportHub.Common.Enums;

namespace SupportHub.ApiTests;

/// <summary>Telegram configured for <c>bags</c> only, with invented secrets.</summary>
public sealed class TenantChannelTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static ApiFactory Factory() => new()
    {
        Settings = new Dictionary<string, string?>
        {
            ["Tenants:bags:Telegram:BotToken"] = "123456:INVENTED-BAGS",
            ["Tenants:bags:Telegram:WebhookSecret"] = "bags-secret",
            ["Tenants:perfume:Telegram:BotToken"] = "654321:INVENTED-PERFUME",
            ["Tenants:perfume:Telegram:WebhookSecret"] = "perfume-secret"
        }
    };

    [Fact]
    [Trait("Req", "TEN-040")]
    public async Task System_status_lists_only_the_tenants_own_channels()
    {
        await using var factory = new ApiFactory
        {
            Settings = new Dictionary<string, string?>
            {
                ["Tenants:bags:Telegram:BotToken"] = "123456:INVENTED-BAGS",
                ["Tenants:bags:Telegram:WebhookSecret"] = "bags-secret"
            }
        };
        using var client = factory.CreateClient();

        var bags = await client.GetFromJsonAsync<SystemStatusDto>(new Uri("/api/t/bags/system/status", UriKind.Relative), Json, TestContext.Current.CancellationToken);
        var perfume = await client.GetFromJsonAsync<SystemStatusDto>(new Uri("/api/t/perfume/system/status", UriKind.Relative), Json, TestContext.Current.CancellationToken);

        Assert.Contains(ChannelType.Telegram, bags!.Channels);
        Assert.DoesNotContain(ChannelType.Telegram, perfume!.Channels);
    }

    [Fact]
    [Trait("Req", "CHN-003")]
    public async Task A_tenant_without_telegram_has_no_telegram_webhook()
    {
        await using var factory = new ApiFactory
        {
            Settings = new Dictionary<string, string?>
            {
                ["Tenants:bags:Telegram:BotToken"] = "123456:INVENTED-BAGS",
                ["Tenants:bags:Telegram:WebhookSecret"] = "bags-secret"
            }
        };
        using var client = factory.CreateClient();

        async Task<HttpStatusCode> PostAsync(string tenant)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"/webhooks/{tenant}/telegram", UriKind.Relative))
            {
                // An update without a message: accepted and ignored, nothing to store.
                Content = new StringContent("""{"update_id":1}""", Encoding.UTF8, "application/json")
            };
            request.Headers.Add("X-Telegram-Bot-Api-Secret-Token", "bags-secret");
            using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
            return response.StatusCode;
        }

        Assert.Equal(HttpStatusCode.NotFound, await PostAsync("perfume"));
        Assert.Equal(HttpStatusCode.OK, await PostAsync("bags"));
    }

    [Fact]
    [Trait("Req", "TEN-041")]
    public async Task A_telegram_update_with_another_tenants_secret_is_rejected()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/webhooks/bags/telegram", UriKind.Relative))
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-Telegram-Bot-Api-Secret-Token", "perfume-secret");

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
