namespace Order.Application;

// FR-ORD-07: how long an order may stay in Created/Confirmed before the
// deadline cancels it (Order__Saga__Timeout, default 5 minutes, docs/07).
public sealed record SagaOptions(TimeSpan Timeout)
{
    public static SagaOptions Default { get; } = new(TimeSpan.FromMinutes(5));
}
