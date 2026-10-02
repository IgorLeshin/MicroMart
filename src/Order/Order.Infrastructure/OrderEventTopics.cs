using Order.Application;

namespace Order.Infrastructure;

// docs/06: <domain>.<aggregate>.v<N>. Which topic each outbox message Type
// goes to - the relay leaves a Type missing here unprocessed. Add an entry
// whenever Order starts publishing a new event type. Public so the relay
// test runs against the real map, not a copy.
public static class OrderEventTopics
{
    public static readonly IReadOnlyDictionary<string, string> ByEventType = new Dictionary<string, string>
    {
        [OrderEvents.CreatedType] = "orders.order.v1",
        [OrderEvents.ConfirmedType] = "orders.order.v1",
        [OrderEvents.CancelledType] = "orders.order.v1",
    };
}
