namespace Order.Domain;

// Snapshot line taken at checkout (ADR-0013) - immutable, no identity beyond
// belonging to its CustomerOrder. Unlike Basket.Domain.BasketItem (added only
// through CustomerBasket.AddItem), the aggregate does not look up Catalog
// itself - Order.Application builds each OrderItem from a batchGetProducts
// result and hands the finished snapshot to CustomerOrder.Create, so the
// constructor has to be public.
public sealed class OrderItem
{
    public Guid ProductId { get; }
    public string ProductName { get; }
    public int Quantity { get; }
    public Money UnitPrice { get; }

    public OrderItem(Guid productId, string productName, int quantity, Money unitPrice)
    {
        EnsureValid(productId, productName, quantity, unitPrice);
        ProductId = productId;
        ProductName = productName;
        Quantity = quantity;
        UnitPrice = unitPrice;
    }

    // Used only by EF Core to materialize rows via backing-field access.
    private OrderItem()
    {
        ProductName = null!;
        UnitPrice = null!;
    }

    private static void EnsureValid(Guid productId, string productName, int quantity, Money unitPrice)
    {
        if (productId == Guid.Empty)
        {
            throw new ArgumentException("Order item must reference a product.", nameof(productId));
        }

        if (string.IsNullOrWhiteSpace(productName))
        {
            throw new ArgumentException("Order item must have a product name.", nameof(productName));
        }

        if (quantity < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(quantity), quantity, "Order item quantity must be at least 1.");
        }

        ArgumentNullException.ThrowIfNull(unitPrice);
    }
}
