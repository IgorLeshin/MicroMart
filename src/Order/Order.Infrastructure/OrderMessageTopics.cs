using Order.Application;

namespace Order.Infrastructure;

// docs/06 "Commands (Kafka)": <recipient domain>.commands.v<N>. Which topic
// each outbox message Type goes to - the relay leaves a Type missing here
// unprocessed. Since orchestration (ADR-0022) Order sends only commands;
// orders.order.v1 is no longer written. Public so the relay test runs
// against the real map, not a copy.
public static class OrderMessageTopics
{
    public const string InventoryCommands = "inventory.commands.v1";
    public const string PaymentCommands = "payments.commands.v1";

    public static readonly IReadOnlyDictionary<string, string> ByType = new Dictionary<string, string>
    {
        [OrderCommands.ReserveStockType] = InventoryCommands,
        [OrderCommands.ReleaseReservationType] = InventoryCommands,
        [OrderCommands.ChargePaymentType] = PaymentCommands,
        [OrderCommands.RefundPaymentType] = PaymentCommands,
    };
}
