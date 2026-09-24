namespace Basket.Infrastructure;

// Plain, JSON-serializable snapshot of a CustomerBasket for Redis
// (System.Text.Json can't serialize CustomerBasket/BasketItem directly -
// both have private/internal constructors by design, DDD-style).
internal sealed record BasketCacheEntry(Guid Id, Guid UserId, IReadOnlyList<BasketCacheItemEntry> Items, DateTimeOffset UpdatedAt);

internal sealed record BasketCacheItemEntry(Guid ProductId, int Quantity);
