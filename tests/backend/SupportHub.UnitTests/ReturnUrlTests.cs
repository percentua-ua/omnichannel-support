using SupportHub.Auth;

namespace SupportHub.UnitTests;

public sealed class ReturnUrlTests
{
    [Theory]
    [Trait("Req", "AUTH-001")]
    [InlineData("/t/bags/inbox?x=1", "/t/bags/inbox?x=1")]
    [InlineData("/", "/")]
    [InlineData(null, "/")]
    [InlineData("", "/")]
    [InlineData("https://evil.example/", "/")]
    [InlineData("//evil.example", "/")]
    [InlineData("/\evil.example", "/")]
    [InlineData("t/bags", "/")]
    [InlineData("/t/bags\r\nSet-Cookie: x", "/")]
    public void Only_local_paths_are_kept(string? returnUrl, string expected) =>
        Assert.Equal(expected, ReturnUrls.Local(returnUrl));
}
