using SupportHub.Common.Helpers;

namespace SupportHub.UnitTests;

[Trait("Req", "AST-006")]
public sealed class PiiMaskerTests
{
    [Theory]
    [InlineData("my card 4111 1111 1111 1111 was charged", "my card [card] was charged")]
    [InlineData("card 4111-1111-1111-1111", "card [card]")]
    [InlineData("write to olena.k@example.com please", "write to [email] please")]
    [InlineData("call me +380 67 123 45 67", "call me [phone]")]
    [InlineData("IBAN UA213223130000026007233566001", "IBAN [iban]")]
    public void Masks_personal_data(string input, string expected) =>
        Assert.Equal(expected, PiiMasker.Mask(input));

    [Theory]
    [InlineData("order 1234567890123 is late")]
    [InlineData("tracking 20450012345678")]
    public void Keeps_numbers_that_are_not_cards(string input) =>
        Assert.Equal(input, PiiMasker.Mask(input));

    [Theory]
    [Trait("Req", "AUTH-009")]
    [InlineData("jane.doe@example.com", "ja***@example.com")]
    [InlineData("a@example.com", "a***@example.com")]
    [InlineData("not-an-email", "[email]")]
    [InlineData("@example.com", "[email]")]
    [InlineData(null, "[email]")]
    public void Emails_are_masked_for_logs(string? email, string expected) =>
        Assert.Equal(expected, PiiMasker.MaskEmail(email));

    [Theory]
    [Trait("Req", "AUTH-009")]
    [InlineData("?access_token=abc.DEF-123&id=1", "?access_token=***&id=1")]
    [InlineData("/hubs/t/perfume/inbox?id=1&access_token=abc", "/hubs/t/perfume/inbox?id=1&access_token=***")]
    [InlineData("GET http://localhost/hubs/t/perfume/inbox?ACCESS_TOKEN=abc HTTP/1.1", "GET http://localhost/hubs/t/perfume/inbox?ACCESS_TOKEN=*** HTTP/1.1")]
    [InlineData("?id=1&my_access_token=abc", "?id=1&my_access_token=abc")]
    [InlineData("no token here", "no token here")]
    public void Access_tokens_in_query_strings_are_masked(string text, string expected) =>
        Assert.Equal(expected, PiiMasker.MaskAccessTokens(text));
}
