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
    // what is there; only Reserve/Release (FR-INV-02) are relative to the current value.
    public void Set(int quantity, DateTimeOffset now)
    {
        if (quantity < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(quantity), quantity, "Quantity cannot be negative.");
        }

        Quantity = quantity;
        UpdatedAt = now;
    }

    // FR-INV-02: units leave the available quantity when a reservation takes
    // them. Reservation.TryReserve checks every item before calling this, so
    // too little stock here is a caller bug - it throws rather than clamping
    // (the FR-INV-04 decrement it replaces clamped at zero).
    public void Reserve(int amount, DateTimeOffset now)
    {
        EnsurePositive(amount);
        if (amount > Quantity)
        {
            throw new InvalidOperationException(
                $"Cannot reserve {amount} units of product {ProductId}: only {Quantity} available.");
        }

        Quantity -= amount;
        UpdatedAt = now;
    }

    // FR-INV-02: release-reservation puts a released reservation's units back.
    public void Release(int amount, DateTimeOffset now)
    {
        EnsurePositive(amount);

        // checked: an admin can PUT a level near int.MaxValue while units are
        // reserved; unchecked addition would wrap to a negative quantity
        // (security review, step 4). Throwing sends the event to the DLQ.
        Quantity = checked(Quantity + amount);
        UpdatedAt = now;
    }

    private static void EnsurePositive(int amount)
    {
        if (amount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), amount, "Amount must be positive.");
        }
    }
}
