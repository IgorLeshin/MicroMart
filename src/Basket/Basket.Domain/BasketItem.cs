namespace Basket.Domain;

// No identity of its own beyond (basket, productId) - mutated only through
// the owning Basket (internal ctor/methods), matching the DDD "aggregate
// boundary" rule: external code never reaches into a child entity directly.
public sealed class BasketItem
{
    public Guid ProductId { get; }
    public int Quantity { get; private set; }

    internal BasketItem(Guid productId, int quantity)
    {
        ProductId = productId;
        Quantity = quantity;
    }

    // Used only by EF Core to materialize rows via backing-field access.
    private BasketItem()
    {
    }

    internal void Increase(int amount) => Quantity += amount;

    internal void SetQuantity(int quantity) => Quantity = quantity;
}
