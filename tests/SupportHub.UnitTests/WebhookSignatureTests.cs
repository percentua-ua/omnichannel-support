using System.Security.Cryptography;
using System.Text;
using SupportHub.Infrastructure.Channels;

namespace SupportHub.UnitTests;

public sealed class WebhookSignatureTests
{
    private static readonly byte[] Body = Encoding.UTF8.GetBytes("""{"object":"instagram"}""");

    private static string Sign(string secret) => Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Body));

    [Fact]
    [Trait("Req", "CHN-026")]
    public void Meta_signature_needs_the_prefix_and_the_app_secret()
    {
        Assert.True(WebhookSignature.IsValid(Body, $"sha256={Sign("app-secret")}", "app-secret", "sha256="));
        Assert.True(WebhookSignature.IsValid(Body, $"sha256={Sign("app-secret").ToUpperInvariant()}", "app-secret", "sha256="));
        Assert.False(WebhookSignature.IsValid(Body, Sign("app-secret"), "app-secret", "sha256="));
        Assert.False(WebhookSignature.IsValid(Body, $"sha256={Sign("other")}", "app-secret", "sha256="));
        Assert.False(WebhookSignature.IsValid(Body, null, "app-secret", "sha256="));
    }

    [Fact]
    [Trait("Req", "CHN-050")]
    public void Viber_signature_is_plain_hex_and_an_empty_secret_never_matches()
    {
        Assert.True(WebhookSignature.IsValid(Body, Sign("viber-token"), "viber-token"));
        Assert.False(WebhookSignature.IsValid(Body, Sign(""), ""));
    }
}
