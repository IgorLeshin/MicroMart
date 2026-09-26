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
}
