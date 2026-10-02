using Order.Application;

namespace Order.Infrastructure;

// FR-ORD-07 configuration (docs/07): Order__Saga__Timeout and
// Order__Saga__SweepInterval, read by Order.Api. Validated at startup
// (security review, step 5): a zero interval would crash the PeriodicTimer
// and stop the host; a zero timeout would cancel every order in flight.
public sealed record SagaSettings
{
    public static readonly TimeSpan Minimum = TimeSpan.FromSeconds(1);

    public SagaSettings(TimeSpan timeout, TimeSpan sweepInterval)
    {
        if (timeout < Minimum)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), timeout, "Order:Saga:Timeout must be at least 1 second.");
        }

        if (sweepInterval < Minimum)
        {
            throw new ArgumentOutOfRangeException(nameof(sweepInterval), sweepInterval, "Order:Saga:SweepInterval must be at least 1 second.");
        }

        Timeout = timeout;
        SweepInterval = sweepInterval;
    }

    public TimeSpan Timeout { get; }

    public TimeSpan SweepInterval { get; }

    public static SagaSettings Default { get; } = new(SagaOptions.Default.Timeout, TimeSpan.FromSeconds(15));
}
