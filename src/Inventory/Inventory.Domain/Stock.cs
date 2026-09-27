namespace Inventory.Domain;

// Stock level for a single productId (FR-INV-01). No dependency on Catalog
// (ADR-0013) - inventory.openapi.yaml is explicit that a productId Catalog
// doesn't know about is accepted, not validated.
public sealed class Stock
{
    public Guid ProductId { get; }
    public int Quantity { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private Stock(Guid productId, int quantity, DateTimeOffset updatedAt)
    {
        ProductId = productId;
        Quantity = quantity;
        UpdatedAt = updatedAt;
    }

    // Used only by EF Core to materialize rows via backing-field access.
    private Stock()
    {
    }

    // PUT /stock/{productId} upserts (inventory.openapi.yaml) - the first call
    // for a productId creates its stock record via this factory.
    public static Stock Create(Guid productId, int quantity, DateTimeOffset now)
    {
        if (productId == Guid.Empty)
        {
            throw new ArgumentException("Stock must belong to a product.", nameof(productId));
        }

        if (quantity < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(quantity), quantity, "Quantity cannot be negative.");
        }

        return new Stock(productId, quantity, now);
    }

    // PUT sets an absolute level (inventory.openapi.yaml) - it does not add to
    // what is there; only Decrease (FR-INV-04) is relative to the current value.
    public void Set(int quantity, DateTimeOffset now)
    {
        if (quantity < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(quantity), quantity, "Quantity cannot be negative.");
        }

        Quantity = quantity;
        UpdatedAt = now;
    }

    // FR-INV-04: order.created decrements per item, simplified (no reservations
    // until phase 6). Never goes negative - Stock.quantity has `minimum: 0` in
    // the contract - and never throws for a shortage: the caller (Application
    // layer) logs it using the returned flag, it never blocks the order.
    public bool Decrease(int amount, DateTimeOffset now)
    {
        if (amount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), amount, "Decrease amount cannot be negative.");
        }

        var isShortage = amount > Quantity;
        Quantity = Math.Max(0, Quantity - amount);
        UpdatedAt = now;
        return isShortage;
    }
}
