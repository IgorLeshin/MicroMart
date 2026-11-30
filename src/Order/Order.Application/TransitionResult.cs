using Order.Domain;

namespace Order.Application;

// Order and Saga are the state after the attempt; both null for NotFound
// and Duplicate, Saga also null for an order without one (docs/07
// "Transition from choreography").
public sealed record TransitionResult(TransitionStatus Status, CustomerOrder? Order, OrderSaga? Saga = null)
{
    public static TransitionResult NotFound { get; } = new(TransitionStatus.NotFound, null);

    public static TransitionResult Duplicate { get; } = new(TransitionStatus.Duplicate, null);
}
