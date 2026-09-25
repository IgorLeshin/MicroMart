using System.Globalization;
using Gateway.Auth;
using Microsoft.AspNetCore.Authentication;
using Shouldly;

namespace Gateway.Tests.Auth;

public sealed class TokenRefreshNeededTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Check_WithNoExpiresAtToken_ReturnsFalse()
    {
        var properties = new AuthenticationProperties();

        TokenRefreshNeeded.Check(properties, Now).ShouldBeFalse();
    }

    [Fact]
    public void Check_WithUnparsableExpiresAt_ReturnsFalse()
    {
        var properties = new AuthenticationProperties();
        properties.StoreTokens([new AuthenticationToken { Name = "expires_at", Value = "not-a-date" }]);

        TokenRefreshNeeded.Check(properties, Now).ShouldBeFalse();
    }

    [Fact]
    public void Check_WellBeforeExpiry_ReturnsFalse()
    {
        var properties = WithExpiresAt(Now.AddMinutes(5));

        TokenRefreshNeeded.Check(properties, Now).ShouldBeFalse();
    }

    [Fact]
    public void Check_WithinBufferOfExpiry_ReturnsTrue()
    {
        var properties = WithExpiresAt(Now.AddSeconds(10));

        TokenRefreshNeeded.Check(properties, Now).ShouldBeTrue();
    }

    [Fact]
    public void Check_AlreadyExpired_ReturnsTrue()
    {
        var properties = WithExpiresAt(Now.AddMinutes(-1));

        TokenRefreshNeeded.Check(properties, Now).ShouldBeTrue();
    }

    private static AuthenticationProperties WithExpiresAt(DateTimeOffset expiresAt)
    {
        var properties = new AuthenticationProperties();
        properties.StoreTokens([new AuthenticationToken
        {
            Name = "expires_at",
            Value = expiresAt.ToString("o", CultureInfo.InvariantCulture),
        }]);
        return properties;
    }
}
