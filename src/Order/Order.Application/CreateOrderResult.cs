using Order.Domain;

namespace Order.Application;

public enum CreateOrderFailureReason
{
    BasketEmpty,
    ItemUnavailable,
    DependencyUnavailable,
}

// ADR-0017: expected business outcomes are a Result, not an exception.
public sealed class CreateOrderResult
{
    public CustomerOrder? Order { get; private init; }

    // True when this call replayed an existing order for a reused
    // Idempotency-Key (FR-ORD-04), rather than creating a new one - the Api
    // layer needs this to decide whether to re-clear the basket.
    public bool WasReplayed { get; private init; }

    public CreateOrderFailureReason? Failure { get; private init; }

    public static CreateOrderResult Created(CustomerOrder order) => new() { Order = order };

    public static CreateOrderResult Replayed(CustomerOrder order) => new() { Order = order, WasReplayed = true };

    public static CreateOrderResult Failed(CreateOrderFailureReason reason) => new() { Failure = reason };
}
