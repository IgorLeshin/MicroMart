using System.Text.Json;
using Basket.Application;
using Basket.Domain;
using Microsoft.Extensions.Caching.Distributed;

namespace Basket.Infrastructure;

// Cache-aside (ADR-0006): PostgreSQL, via the wrapped BasketRepository, is
// the source of truth. Redis only speeds up reads and can be lost without
// losing data - a cache miss or a Redis outage falls straight through to
// Postgres, never the other way around. Writes populate the cache with the
// value just persisted (write-through, not invalidate-then-miss) since the
// most common basket flow is "change it, then immediately look at it".
//
// GetByUserIdAsync vs GetTrackedByUserIdAsync (code-reviewer CRITICAL fix):
// a cache hit here reconstructs a CustomerBasket from Redis JSON - it is
// NOT tracked by any DbContext, so if a caller mutated it and passed it to
// SaveAsync, EF Core would silently do nothing (no exception, no rows
// written) because SaveChangesAsync only flushes entities it's actually
// tracking. GetByUserIdAsync is therefore display-only; every write handler
// must call GetTrackedByUserIdAsync instead, which never reads Redis.
public sealed class CachedBasketRepository(BasketRepository inner, IDistributedCache cache) : IBasketRepository
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<CustomerBasket?> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken)
    {
        var cached = await cache.GetStringAsync(CacheKey(userId), cancellationToken);
        if (cached is not null)
        {
            var entry = JsonSerializer.Deserialize<BasketCacheEntry>(cached, JsonOptions);
            if (entry is not null)
            {
                return ToBasket(entry);
            }
        }

        var basket = await inner.GetTrackedByUserIdAsync(userId, cancellationToken);
        if (basket is not null)
        {
            await PopulateAsync(basket, cancellationToken);
        }

        return basket;
    }

    public async Task<CustomerBasket?> GetTrackedByUserIdAsync(Guid userId, CancellationToken cancellationToken)
    {
        var basket = await inner.GetTrackedByUserIdAsync(userId, cancellationToken);
        if (basket is not null)
        {
            // Keeps display reads warm even though this read itself never
            // consults the cache - harmless and free, not required for
            // correctness (only GetByUserIdAsync's own miss path is).
            await PopulateAsync(basket, cancellationToken);
        }

        return basket;
    }

    public async Task<bool> AddAsync(CustomerBasket basket, CancellationToken cancellationToken)
    {
        var added = await inner.AddAsync(basket, cancellationToken);
        if (added)
        {
            // Only on a real win - if this lost the create race, the
            // caller re-reads via GetTrackedByUserIdAsync, which populates
            // the cache correctly from the winner's row (nothing was cached
            // for this brand-new user before).
            await PopulateAsync(basket, cancellationToken);
        }

        return added;
    }

    public async Task SaveAsync(CustomerBasket basket, CancellationToken cancellationToken)
    {
        await inner.SaveAsync(basket, cancellationToken);
        await PopulateAsync(basket, cancellationToken);
    }

    // No cache eviction here: a basket idle long enough to be a retention
    // candidate (default 90 days, FR-BSK-02) cannot realistically also be
    // sitting in this cache (CacheDuration is 10 minutes) - the existing TTL
    // already guarantees Redis never outlives what this just deleted from
    // Postgres, so there's nothing to actively invalidate.
    public Task<int> DeleteStaleAsync(DateTimeOffset olderThan, CancellationToken cancellationToken) =>
        inner.DeleteStaleAsync(olderThan, cancellationToken);

    private Task PopulateAsync(CustomerBasket basket, CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(ToCacheEntry(basket), JsonOptions);
        var options = new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = CacheDuration };
        return cache.SetStringAsync(CacheKey(basket.UserId), json, options, cancellationToken);
    }

    private static string CacheKey(Guid userId) => $"basket:{userId}";

    private static BasketCacheEntry ToCacheEntry(CustomerBasket basket) =>
        new(basket.Id, basket.UserId, basket.Items.Select(i => new BasketCacheItemEntry(i.ProductId, i.Quantity)).ToList(), basket.UpdatedAt);

    private static CustomerBasket ToBasket(BasketCacheEntry entry) =>
        CustomerBasket.FromExisting(entry.Id, entry.UserId, entry.UpdatedAt, entry.Items.Select(i => (i.ProductId, i.Quantity)));
}
