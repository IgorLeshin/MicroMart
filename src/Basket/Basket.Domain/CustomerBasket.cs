namespace Basket.Domain;

// Named CustomerBasket, not Basket: a type named exactly "Basket" is
// unreferenceable (unqualified) from any sibling namespace under the shared
// "Basket" root (Basket.Application, Basket.Infrastructure, Basket.Api) -
// C# resolves the bare identifier to the enclosing namespace segment first
// (CS0118). The OpenAPI contract still calls the schema "Basket" - that's
// just JSON naming, no clash there.
public sealed class CustomerBasket
{
    private readonly List<BasketItem> _items = [];

    public Guid Id { get; }
    public Guid UserId { get; }
    // Private set, not init-only: every mutator below bumps it - FR-BSK-02's
    // 90-day retention is measured from here (the cleanup job itself is a
    // later step, but the field a basket needs for it starts now).
    public DateTimeOffset UpdatedAt { get; private set; }
    public IReadOnlyCollection<BasketItem> Items => _items;

    private CustomerBasket(Guid id, Guid userId, DateTimeOffset updatedAt)
    {
        Id = id;
        UserId = userId;
        UpdatedAt = updatedAt;
    }

    // Used only by EF Core to materialize rows via backing-field access
    // (CustomerBasket has no public setters); application code always goes
    // through CreateEmpty/FromExisting below.
    private CustomerBasket()
    {
    }

    public static CustomerBasket CreateEmpty(Guid userId, DateTimeOffset now)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Basket must belong to a user.", nameof(userId));
        }

        return new CustomerBasket(Guid.CreateVersion7(), userId, now);
    }

    // Reconstructs a basket from already-known-valid data: EF Core
    // materializes rows via the private parameterless constructor instead
    // (this is not that path), but the Redis cache-aside layer
    // (Basket.Infrastructure) needs exactly this - a cache hit deserializes
    // to plain data, not to BasketItem, since BasketItem's constructor is
    // internal to this assembly. Items as primitive tuples, not BasketItem,
    // for the same reason - a caller outside Basket.Domain cannot construct
    // a BasketItem to pass in.
    public static CustomerBasket FromExisting(Guid id, Guid userId, DateTimeOffset updatedAt, IEnumerable<(Guid ProductId, int Quantity)> items)
    {
        var basket = new CustomerBasket(id, userId, updatedAt);
        basket._items.AddRange(items.Select(i => new BasketItem(i.ProductId, i.Quantity)));
        return basket;
    }

    // Adds a new line, or increases an existing one's quantity (FR-BSK-01:
    // "add to basket" on a product already present is a quantity bump, not a
    // duplicate line or a rejected request).
    public void AddItem(Guid productId, int quantity, DateTimeOffset now)
    {
        EnsureValidQuantity(quantity);
        var existing = _items.Find(i => i.ProductId == productId);
        if (existing is null)
        {
            _items.Add(new BasketItem(productId, quantity));
        }
        else
        {
            EnsureValidQuantity(existing.Quantity + quantity);
            existing.Increase(quantity);
        }

        UpdatedAt = now;
    }

    // False, not throw, when productId isn't in the basket - "set the
    // quantity of a line that isn't there" is a 404 for the caller to
    // render, matching Catalog's HideAsync/ShowAsync not-found handling.
    public bool SetItemQuantity(Guid productId, int quantity, DateTimeOffset now)
    {
        EnsureValidQuantity(quantity);
        var existing = _items.Find(i => i.ProductId == productId);
        if (existing is null)
        {
            return false;
        }

        existing.SetQuantity(quantity);
        UpdatedAt = now;
        return true;
    }

    public bool RemoveItem(Guid productId, DateTimeOffset now)
    {
        var removed = _items.RemoveAll(i => i.ProductId == productId) > 0;
        if (removed)
        {
            UpdatedAt = now;
        }

        return removed;
    }

    // FR-BSK-04: Order calls this right after taking its checkout snapshot -
    // no-op (UpdatedAt untouched) on an already-empty basket, same
    // "no state change if nothing happened" rule as RemoveItem above.
    public void Clear(DateTimeOffset now)
    {
        if (_items.Count == 0)
        {
            return;
        }

        _items.Clear();
        UpdatedAt = now;
    }

    private static void EnsureValidQuantity(int quantity)
    {
        if (quantity < QuantityLimits.Min || quantity > QuantityLimits.Max)
        {
            throw new ArgumentOutOfRangeException(
                nameof(quantity), quantity, $"Quantity must be between {QuantityLimits.Min} and {QuantityLimits.Max}.");
        }
    }
}
