using System.Diagnostics.CodeAnalysis;

namespace Payment.Infrastructure.Provider;

// Immutable; FakeProviderSettingsStore swaps whole instances, so a charge
// attempt reads mode and rate from one consistent snapshot.
public sealed record FakeProviderSettings
{
    public const double DefaultFailureRate = 0.5;

    private FakeProviderSettings(FakeProviderMode mode, double failureRate)
    {
        Mode = mode;
        FailureRate = failureRate;
    }

    public FakeProviderMode Mode { get; }

    public double FailureRate { get; }

    // One validation for both entry points - startup configuration and
    // PUT /fake-provider. The mode must be one of the names exactly
    // (Enum.TryParse would also accept "1" or "succeed"); the rate is a
    // probability, and NaN fails the range check.
    public static bool TryCreate(string? mode, double failureRate, [NotNullWhen(true)] out FakeProviderSettings? settings)
    {
        settings = null;
        if (mode is null || !Enum.GetNames<FakeProviderMode>().Contains(mode, StringComparer.Ordinal))
        {
            return false;
        }

        if (!(failureRate is >= 0 and <= 1))
        {
            return false;
        }

        settings = new FakeProviderSettings(Enum.Parse<FakeProviderMode>(mode), failureRate);
        return true;
    }
}
