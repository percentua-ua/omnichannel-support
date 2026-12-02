using SupportHub.Integrations;

namespace SupportHub.UnitTests;

public sealed class TenantWebhookUrlTests
{
    [Theory]
    [Trait("Req", "TEN-043")]
    [InlineData("https://x.example/webhooks/bags/telegram", true)]
    [InlineData("https://x.example/base/webhooks/bags/telegram/", true)]
    [InlineData("https://x.example/webhooks/perfume/telegram", false)]
    [InlineData("https://x.example/webhooks/bags/viber", false)]
    [InlineData("https://x.example/webhooks/telegram", false)]
    [InlineData("not a url", false)]
    [InlineData(null, false)]
    public void A_webhook_url_must_end_with_the_tenants_own_path(string? url, bool accepted) =>
        Assert.Equal(accepted, TenantWebhookUrl.IsFor(url, "bags", "telegram"));
}
