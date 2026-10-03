namespace Order.Domain;

// Named CustomerOrder, not Order: a type named exactly "Order" is
// unreferenceable (unqualified) from any sibling namespace under the shared
// "Order" root (Order.Application, Order.Infrastructure, Order.Api) - C#
// resolves the bare identifier to the enclosing namespace segment first
// (CS0118), the same issue Basket.Domain.CustomerBasket documents. The
// OpenAPI contract still calls the schema "Order" - that's just JSON naming,
// no clash there.
public sealed class CustomerOrder
{
    private readonly List<OrderItem> _items = [];

    public Guid Id { get; }
    public Guid UserId { get; }
    public OrderStatus Status { get; private set; }

    // Set exactly when Status is Cancelled (order.openapi.yaml).
    public CancellationReason? CancellationReason { get; private set; }
    public IReadOnlyCollection<OrderItem> Items => _items;
    public Money TotalAmount { get; }
    public DateTimeOffset CreatedAt { get; }

    private CustomerOrder(Guid id, Guid userId, IEnumerable<OrderItem> items, Money totalAmount, DateTimeOffset createdAt)
    {
        Id = id;
        UserId = userId;
        _items.AddRange(items);
        Status = OrderStatus.Created;
        TotalAmount = totalAmount;
        CreatedAt = createdAt;
    }

    // Used only by EF Core to materialize rows via backing-field access.
    private CustomerOrder()
    {
        TotalAmount = null!;
    }

    // The only way a CustomerOrder comes into existence (FR-ORD-01) - always
    // starts Created (FR-ORD-02), with items already priced: the checkout-time
    // Catalog/Basket snapshot (ADR-0013) happens before this is called, in
    // Application - this constructor only enforces what a valid order looks
    // like, it does not go fetch anything itself.
    public static CustomerOrder Create(Guid userId, IReadOnlyCollection<OrderItem> items, DateTimeOffset now)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Order must belong to a user.", nameof(userId));
        }

        if (items is null || items.Count == 0)
        {
            throw new ArgumentException("Order must have at least one item.", nameof(items));
        }

        var currency = items.First().UnitPrice.Currency;
        if (items.Any(i => i.UnitPrice.Currency != currency))
        {
            throw new ArgumentException("Order items must all use the same currency.", nameof(items));
        }

        var total = Money.Create(items.Sum(i => i.UnitPrice.Amount * i.Quantity), currency);
        return new CustomerOrder(Guid.CreateVersion7(), userId, items, total, now);
    }

    // reservation.created (docs/07): stock is held, payment may start.
    public TransitionOutcome Confirm() => MoveTo(OrderStatus.Confirmed, from: OrderStatus.Created);

    // payment.succeeded.
    public TransitionOutcome MarkPaid() => MoveTo(OrderStatus.Paid, from: OrderStatus.Confirmed);

    // FR-ORD-05: admin marks a paid order as shipped. Final.
    public TransitionOutcome Complete() => MoveTo(OrderStatus.Completed, from: OrderStatus.Paid);

    // FR-ORD-02/06/07: each reason may cancel only from the statuses where it
    // can happen. An already cancelled order keeps its first reason - the
    // saga does not send a second round of compensation commands.
    public TransitionOutcome Cancel(CancellationReason reason)
    {
        if (Status == OrderStatus.Cancelled)
        {
            return TransitionOutcome.AlreadyInState;
        }

        if (!CancellableFrom(reason).Contains(Status))
        {
            return TransitionOutcome.NotAllowed;
        }

        Status = OrderStatus.Cancelled;
        CancellationReason = reason;
        return TransitionOutcome.Applied;
    }

    private TransitionOutcome MoveTo(OrderStatus target, OrderStatus from)
    {
        if (Status == target)
        {
            return TransitionOutcome.AlreadyInState;
        }

        if (Status != from)
        {
            return TransitionOutcome.NotAllowed;
        }

        Status = target;
        return TransitionOutcome.Applied;
    }

    private static OrderStatus[] CancellableFrom(CancellationReason reason) => reason switch
    {
        Domain.CancellationReason.OutOfStock => [OrderStatus.Created],
        Domain.CancellationReason.PaymentFailed => [OrderStatus.Confirmed],
        Domain.CancellationReason.Timeout => [OrderStatus.Created, OrderStatus.Confirmed],
        Domain.CancellationReason.CustomerRequest => [OrderStatus.Created, OrderStatus.Confirmed, OrderStatus.Paid],
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "Unknown cancellation reason."),
    };
}
