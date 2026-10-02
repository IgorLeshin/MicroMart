namespace Payment.Infrastructure.Provider;

// The fake provider's current behavior: from configuration at startup,
// switchable through PUT /fake-provider where that is enabled. In memory per
// replica and lost on restart - a test lever, not configuration
// (payment.openapi.yaml). Singleton; reads and writes swap one reference.
public sealed class FakeProviderSettingsStore(FakeProviderSettings initial)
{
    private FakeProviderSettings _current = initial;

    public FakeProviderSettings Current => Volatile.Read(ref _current);

    public void Set(FakeProviderSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Volatile.Write(ref _current, settings);
    }
}
