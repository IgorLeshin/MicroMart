namespace Inventory.Domain;

// One product line of a reservation (and of the order.created request it
// came from). A record, so two items with the same values are equal.
public sealed record ReservationItem
{
    public Guid ProductId { get; }
    public int Quantity { get; }

    public ReservationItem(Guid productId, int quantity)
    {
        if (quantity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(quantity), quantity, "Quantity must be positive.");
        }

        ProductId = productId;
        Quantity = quantity;
    }
}
