using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SupportHub.Api.Controllers;

namespace SupportHub.ApiTests;

/// <summary>The shared Meta webhooks with two tenants, each with its own (invented) Meta app settings.</summary>
public sealed class MetaWebhookTests
{
    private const string PerfumeSecret = "perfume-app-secret";
    private const string BagsSecret = "bags-app-secret";
    private const string PerfumeAccount = "17841400000000001";
    private const string BagsAccount = "17841400000000002";
    private const string PerfumePhone = "106540352242922";

    private static ApiFactory Factory() => new()
    {
        Settings = new Dictionary<string, string?>
        {
            ["Tenants:perfume:Meta:AppSecret"] = PerfumeSecret,
            ["Tenants:perfume:Meta:VerifyToken"] = "abc",
            ["Tenants:perfume:WhatsApp:AccessToken"] = "wa-token",
            ["Tenants:perfume:WhatsApp:PhoneNumberId"] = PerfumePhone,
            ["Tenants:perfume:WhatsApp:BusinessAccountId"] = "WABA",
            ["Tenants:perfume:Instagram:AccessToken"] = "ig-token",
            ["Tenants:perfume:Instagram:AccountId"] = PerfumeAccount,
            ["Tenants:bags:Meta:AppSecret"] = BagsSecret,
            ["Tenants:bags:Meta:VerifyToken"] = "bags-verify",
            ["Tenants:bags:Instagram:AccessToken"] = "ig-token-2",
            ["Tenants:bags:Instagram:AccountId"] = BagsAccount
        }
    };

    private static string Sign(string body, string secret) =>
        "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(body)));

    /// <summary>Entries without messaging events: routed and signature-checked, but nothing to store.</summary>
    private static string InstagramBody(params string[] accounts) =>
        $$"""{"object":"instagram","entry":[{{string.Join(",", accounts.Select(a => $$"""{"id":"{{a}}","time":1795600000000,"messaging":[]}"""))}}]}""";

    private static async Task<HttpStatusCode> PostAsync(WebApplicationFactory<Program> factory, string path, string body, string signature)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative))
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-Hub-Signature-256", signature);
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return response.StatusCode;
    }

    private static async Task<HttpResponseMessage> VerifyAsync(ApiFactory factory, string channel, string token)
    {
        using var client = factory.CreateClient();
        return await client.GetAsync(
            new Uri($"/webhooks/meta/{channel}?hub.mode=subscribe&hub.verify_token={token}&hub.challenge=42", UriKind.Relative),
            TestContext.Current.CancellationToken);
    }

    [Fact]
    [Trait("Req", "CHN-025")]
    public async Task Verification_echoes_the_challenge_for_any_tenants_token()
    {
        await using var factory = Factory();

        using var perfume = await VerifyAsync(factory, "whatsapp", "abc");
        using var bags = await VerifyAsync(factory, "instagram", "bags-verify");

        Assert.Equal(HttpStatusCode.OK, perfume.StatusCode);
        Assert.Equal("42", await perfume.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(HttpStatusCode.OK, bags.StatusCode);
    }

    [Fact]
    [Trait("Req", "CHN-025")]
    public async Task Verification_with_a_wrong_token_is_forbidden()
    {
        await using var factory = Factory();

        using var response = await VerifyAsync(factory, "instagram", "xyz");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    [Trait("Req", "CHN-026")]
    public async Task Body_signed_with_another_secret_is_rejected()
    {
        await using var factory = Factory();
        var body = InstagramBody(PerfumeAccount);

        Assert.Equal(HttpStatusCode.Unauthorized, await PostAsync(factory, "/webhooks/meta/instagram", body, Sign(body, "other-secret")));
    }

    [Fact]
    [Trait("Req", "CHN-026")]
    [Trait("Req", "CHN-029")]
    public async Task Each_entry_is_checked_with_the_secret_of_the_tenant_it_is_routed_to()
    {
        await using var factory = Factory();
        var perfume = InstagramBody(PerfumeAccount);
        var bags = InstagramBody(BagsAccount);
        var both = InstagramBody(PerfumeAccount, BagsAccount);

        Assert.Equal(HttpStatusCode.OK, await PostAsync(factory, "/webhooks/meta/instagram", perfume, Sign(perfume, PerfumeSecret)));
        Assert.Equal(HttpStatusCode.OK, await PostAsync(factory, "/webhooks/meta/instagram", bags, Sign(bags, BagsSecret)));
        Assert.Equal(HttpStatusCode.Unauthorized, await PostAsync(factory, "/webhooks/meta/instagram", bags, Sign(bags, PerfumeSecret)));
        Assert.Equal(HttpStatusCode.Unauthorized, await PostAsync(factory, "/webhooks/meta/instagram", both, Sign(both, PerfumeSecret)));
    }

    [Fact]
    [Trait("Req", "CHN-024")]
    public async Task An_entry_for_no_tenant_is_ignored_with_200_and_one_masked_warning()
    {
        var log = new RecordingLogger();
        await using var tenants = Factory();
        await using var factory = tenants.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<ILogger<MetaWebhooksController>>(log)));
        var body = InstagramBody("17841499999999999", "17841499999999998", "17841499999999997");

        Assert.Equal(HttpStatusCode.OK, await PostAsync(factory, "/webhooks/meta/instagram", body, Sign(body, PerfumeSecret)));

        var warning = Assert.Single(log.Warnings);
        Assert.Contains(" 3 ", warning, StringComparison.Ordinal);
        Assert.Contains("***********9999", warning, StringComparison.Ordinal);
        Assert.DoesNotContain("17841499999999999", warning, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "CHN-024")]
    [Trait("Req", "CHN-026")]
    public async Task A_delivery_without_a_valid_signature_is_rejected_before_routing()
    {
        await using var factory = Factory();
        var unknown = InstagramBody("17841499999999999");
        var ours = InstagramBody(PerfumeAccount);

        // The same answer whether or not the recipient is ours, so unsigned calls can't probe our ids.
        Assert.Equal(HttpStatusCode.Unauthorized, await PostAsync(factory, "/webhooks/meta/instagram", unknown, Sign(unknown, "any-secret")));
        Assert.Equal(HttpStatusCode.Unauthorized, await PostAsync(factory, "/webhooks/meta/instagram", ours, Sign(ours, "any-secret")));
        Assert.Equal(HttpStatusCode.Unauthorized, await PostAsync(factory, "/webhooks/meta/whatsapp", "not json", ""));
    }

    [Fact]
    [Trait("Req", "CHN-026")]
    public async Task Signed_body_that_is_not_json_is_a_bad_request()
    {
        await using var factory = Factory();

        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(factory, "/webhooks/meta/whatsapp", "not json", Sign("not json", PerfumeSecret)));
    }

    [Fact]
    [Trait("Req", "CHN-026")]
    public async Task Signed_change_without_messages_is_acknowledged()
    {
        await using var factory = Factory();
        var body = """{"object":"whatsapp_business_account","entry":[{"id":"WABA","changes":[{"field":"messages","value":{"messaging_product":"whatsapp","metadata":{"phone_number_id":"""
            + $"\"{PerfumePhone}\"" + "}}}]}]}";

        Assert.Equal(HttpStatusCode.OK, await PostAsync(factory, "/webhooks/meta/whatsapp", body, Sign(body, PerfumeSecret)));
    }

    [Fact]
    [Trait("Req", "CHN-025")]
    public async Task Disabled_channel_has_no_webhook()
    {
        await using var factory = new ApiFactory();

        using var response = await VerifyAsync(factory, "whatsapp", "abc");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    /// <summary>Keeps the rendered warnings of the controller.</summary>
    private sealed class RecordingLogger : ILogger<MetaWebhooksController>
    {
        private readonly List<string> _warnings = [];

        public IReadOnlyList<string> Warnings
        {
            get
            {
                lock (_warnings)
                {
                    return [.. _warnings];
                }
            }
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
            {
                lock (_warnings)
                {
                    _warnings.Add(formatter(state, exception));
                }
            }
        }
    }
}
