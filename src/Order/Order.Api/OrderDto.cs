namespace Order.Api;

// CancellationReason is null unless Status is Cancelled (order.openapi.yaml).
public sealed record OrderDto(
    Guid Id,
    Guid UserId,
    string Status,
    string? CancellationReason,
    IReadOnlyList<OrderItemDto> Items,
    MoneyDto TotalAmount,
    DateTimeOffset CreatedAt);
