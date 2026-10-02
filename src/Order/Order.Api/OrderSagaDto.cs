namespace Order.Api;

// order.openapi.yaml OrderSaga (getOrderSaga, admin only).
public sealed record OrderSagaDto(
    Guid OrderId,
    string State,
    bool ReleasePending,
    bool RefundPending,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);
