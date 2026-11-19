using System.Security.Cryptography;
using System.Text;

namespace SupportHub.Infrastructure.Channels;

/// <summary>HMAC-SHA256 webhook signatures (Meta: <c>sha256=&lt;hex&gt;</c>, Viber: <c>&lt;hex&gt;</c>).</summary>
public static class WebhookSignature
{
    public static bool IsValid(byte[] body, string? received, string secret, string prefix = "")
    {
        if (string.IsNullOrEmpty(secret) || received is null || !received.StartsWith(prefix, StringComparison.Ordinal))
        {
            return false;
        }
        var expected = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body));
        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(received[prefix.Length..].ToLowerInvariant()),
            Encoding.ASCII.GetBytes(expected));
    }

    public static bool SecretMatches(string? received, string expected) =>
        !string.IsNullOrEmpty(expected)
        && received is not null
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(received), Encoding.UTF8.GetBytes(expected));
}
