using global::Gateway.Auth;

namespace Gateway.Tests.Auth;

public sealed class LocalUrlTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http://evil.example/phish")]
    [InlineData("https://evil.example")]
    [InlineData("//evil.example")]
    [InlineData("/\\evil.example")]
    [InlineData("evil.example")]
    public void OrDefault_WithNonLocalValue_ReturnsFallback(string? returnUrl)
    {
        var result = LocalUrl.OrDefault(returnUrl);

        result.ShouldBe("/");
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/products/123")]
    [InlineData("/products?category=mugs")]
    public void OrDefault_WithLocalPath_ReturnsItUnchanged(string returnUrl)
    {
        var result = LocalUrl.OrDefault(returnUrl);

        result.ShouldBe(returnUrl);
    }
}
