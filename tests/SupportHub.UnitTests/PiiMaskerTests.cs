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
}
