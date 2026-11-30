namespace Inventory.Domain;

// Stock held for one order (FR-INV-02, docs/07-order-saga.md). Keyed by
// orderId: one reservation per order, which also makes a second reserve-stock
// for the same order (a redelivery with a new eventId) unable to reserve twice.
public sealed class Reservation
{
    private readonly List<ReservationItem> _items = [];

    public Guid OrderId { get; }
    public ReservationStatus Status { get; private set; }
    public IReadOnlyCollection<ReservationItem> Items => _items;
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private Reservation(Guid orderId, IEnumerable<ReservationItem> items, DateTimeOffset now)
    {
        OrderId = orderId;
        _items.AddRange(items);
        Status = ReservationStatus.Reserved;
        CreatedAt = now;
        UpdatedAt = now;
    }

    // Used only by EF Core to materialize rows via backing-field access.
    private Reservation()
    {
    }

    // FR-INV-02/03 "all or nothing": every item is checked against the stocks
    // the caller loaded (and locked) before any of them is changed. Lines for
    // the same product are summed first - checked separately, two lines of 2
    // against 3 available would both pass. stocks holds only the products that
    // have a stock record; a missing one counts as 0 available.
    public static ReservationAttempt TryReserve(
        Guid orderId,
        IReadOnlyCollection<ReservationItem> requested,
        IReadOnlyDictionary<Guid, Stock> stocks,
        DateTimeOffset now)
    {
        if (orderId == Guid.Empty)
        {
            throw new ArgumentException("Reservation must belong to an order.", nameof(orderId));
        }

        if (requested is null || requested.Count == 0)
        {
            throw new ArgumentException("Reservation must have at least one item.", nameof(requested));
        }

        var demand = requested
            .GroupBy(i => i.ProductId)
            .Select(g => new ReservationItem(g.Key, g.Sum(i => i.Quantity)))
            .ToList();

        var shortages = demand
            .Select(i => new StockShortage(i.ProductId, i.Quantity, stocks.TryGetValue(i.ProductId, out var s) ? s.Quantity : 0))
            .Where(s => s.Requested > s.Available)
            .ToList();
        if (shortages.Count > 0)
        {
            return new ReservationAttempt(null, shortages);
        }

        foreach (var item in demand)
        {
            stocks[item.ProductId].Reserve(item.Quantity, now);
        }

        return new ReservationAttempt(new Reservation(orderId, demand, now), []);
    }

    // FR-INV-02 compensation for release-reservation. False when already
    // released: the event is delivered at least once, and the units must not
    // go back twice. stocks must contain every reserved product - they all had
    // a stock record when reserved, and stock records are never deleted.
    public bool Release(IReadOnlyDictionary<Guid, Stock> stocks, DateTimeOffset now)
    {
        if (Status == ReservationStatus.Released)
        {
            return false;
        }

        var missing = _items.FirstOrDefault(i => !stocks.ContainsKey(i.ProductId));
        if (missing is not null)
        {
            throw new InvalidOperationException(
                $"Cannot release reservation for order {OrderId}: no stock record for product {missing.ProductId}.");
        }

        foreach (var item in _items)
        {
            stocks[item.ProductId].Release(item.Quantity, now);
        }

        Status = ReservationStatus.Released;
        UpdatedAt = now;
        return true;
    }
}
