using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace SupportHub.ApiTests;

public sealed class MetaWebhookTests
{
    private const string AppSecret = "app-secret";

    private static ApiFactory Factory() => new()
    {
        Settings = new Dictionary<string, string?>
        {
            ["Meta:AppSecret"] = AppSecret,
            ["Meta:VerifyToken"] = "abc",
            ["WhatsApp:AccessToken"] = "wa-token",
            ["WhatsApp:PhoneNumberId"] = "106540352242922",
            ["WhatsApp:BusinessAccountId"] = "WABA",
            ["Instagram:AccessToken"] = "ig-token",
            ["Instagram:AccountId"] = "17841400000000000"
        }
    };

    private static string Sign(string body, string secret) =>
        "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(body)));

    private static async Task<HttpStatusCode> PostAsync(ApiFactory factory, string path, string body, string signature)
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

    [Fact]
    [Trait("Req", "CHN-025")]
    public async Task Verification_echoes_the_challenge_for_the_right_token()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(
            new Uri("/webhooks/whatsapp?hub.mode=subscribe&hub.verify_token=abc&hub.challenge=42", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("42", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    [Trait("Req", "CHN-025")]
    public async Task Verification_with_a_wrong_token_is_forbidden()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(
            new Uri("/webhooks/instagram?hub.mode=subscribe&hub.verify_token=xyz&hub.challenge=42", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    [Trait("Req", "CHN-026")]
    public async Task Body_signed_with_another_secret_is_rejected()
    {
        await using var factory = Factory();
        const string body = """{"object":"instagram","entry":[]}""";

        Assert.Equal(HttpStatusCode.Unauthorized, await PostAsync(factory, "/webhooks/instagram", body, Sign(body, "other-secret")));
    }

    [Fact]
    [Trait("Req", "CHN-026")]
    public async Task Signed_body_that_is_not_json_is_a_bad_request()
    {
        await using var factory = Factory();

        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(factory, "/webhooks/whatsapp", "not json", Sign("not json", AppSecret)));
    }

    [Fact]
    [Trait("Req", "CHN-026")]
    public async Task Signed_status_update_is_acknowledged()
    {
        await using var factory = Factory();
        const string body = """{"object":"whatsapp_business_account","entry":[]}""";

        Assert.Equal(HttpStatusCode.OK, await PostAsync(factory, "/webhooks/whatsapp", body, Sign(body, AppSecret)));
    }

    [Fact]
    [Trait("Req", "CHN-025")]
    public async Task Disabled_channel_has_no_webhook()
    {
        await using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(
            new Uri("/webhooks/whatsapp?hub.mode=subscribe&hub.verify_token=abc&hub.challenge=42", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
