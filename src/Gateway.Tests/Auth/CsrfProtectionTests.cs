using global::Gateway.Auth;
using Microsoft.AspNetCore.Http;

namespace Gateway.Tests.Auth;

public sealed class CsrfProtectionTests
{
    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    public void RequiresValidation_ForMutatingMethodUnderApiV1_ReturnsTrue(string method)
    {
        CsrfProtection.RequiresValidation(method, "/api/v1/basket").ShouldBeTrue();
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("HEAD")]
    [InlineData("OPTIONS")]
    public void RequiresValidation_ForSafeMethodUnderApiV1_ReturnsFalse(string method)
    {
        CsrfProtection.RequiresValidation(method, "/api/v1/products").ShouldBeFalse();
    }

    [Theory]
    [InlineData("/bff/login")]
    [InlineData("/bff/logout")]
    [InlineData("/health/live")]
    public void RequiresValidation_ForMutatingMethodOutsideApiV1_ReturnsFalse(string path)
    {
        CsrfProtection.RequiresValidation("POST", path).ShouldBeFalse();
    }
}
