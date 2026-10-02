using Order.Domain;

namespace Order.Application;

// Order is the state after the attempt; null for NotFound and Duplicate.
public sealed record TransitionResult(TransitionStatus Status, CustomerOrder? Order)
{
    public static TransitionResult NotFound { get; } = new(TransitionStatus.NotFound, null);

    public static TransitionResult Duplicate { get; } = new(TransitionStatus.Duplicate, null);
}
