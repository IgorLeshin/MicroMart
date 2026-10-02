using Payment.Infrastructure.Provider;

namespace Payment.Infrastructure.Tests;

public sealed class FakeProviderSettingsTests
{
    [Theory]
    [InlineData("Succeed", 0.5, FakeProviderMode.Succeed)]
    [InlineData("Decline", 0, FakeProviderMode.Decline)]
    [InlineData("Timeout", 1, FakeProviderMode.Timeout)]
    [InlineData("Random", 0.25, FakeProviderMode.Random)]
    public void TryCreate_AcceptsEveryModeNameAndARateBetweenZeroAndOne(string mode, double rate, FakeProviderMode expected)
    {
        FakeProviderSettings.TryCreate(mode, rate, out var settings).ShouldBeTrue();

        settings!.Mode.ShouldBe(expected);
        settings.FailureRate.ShouldBe(rate);
    }

    // Enum.TryParse would accept all of these.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("succeed")]
    [InlineData("1")]
    [InlineData("Succeed,Decline")]
    [InlineData("Explode")]
    public void TryCreate_RejectsAnythingButAnExactModeName(string? mode) =>
        FakeProviderSettings.TryCreate(mode, 0.5, out _).ShouldBeFalse();

    [Theory]
    [InlineData(-0.01)]
    [InlineData(1.01)]
    [InlineData(double.NaN)]
    public void TryCreate_RejectsARateOutsideZeroToOne(double rate) =>
        FakeProviderSettings.TryCreate("Random", rate, out _).ShouldBeFalse();
}
