using System.Text.Json;
using Basket.Application;
using Basket.Domain;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Basket.Infrastructure;

// Cache-aside (ADR-0006): PostgreSQL, via the wrapped BasketRepository, is
// the source of truth. Redis only speeds up reads and can be lost without
// losing data. Writes populate the cache with the value just persisted
// (write-through, not invalidate-then-miss) since the most common basket
// flow is "change it, then immediately look at it".
//
// Redis outage (NFR-REL-03): every cache call goes through TryGetCachedAsync
// or TryPopulateAsync, which treat a Redis failure as a miss and log a
// warning - a basket request never fails because of the cache. Paired with
// BasketRedisConfiguration (fail fast, 1 s timeouts), so the request doesn't
// wait out the outage either. Accepted cost: a write-through that fails
// leaves the previous snapshot in Redis until its TTL - stale display only,
// since write handlers read via GetTrackedByUserIdAsync (below).
//
// GetByUserIdAsync vs GetTrackedByUserIdAsync (code-reviewer CRITICAL fix):
// a cache hit here reconstructs a CustomerBasket from Redis JSON - it is
// NOT tracked by any DbContext, so if a caller mutated it and passed it to
// SaveAsync, EF Core would silently do nothing (no exception, no rows
// written) because SaveChangesAsync only flushes entities it's actually
// tracking. GetByUserIdAsync is therefore display-only; every write handler
// must call GetTrackedByUserIdAsync instead, which never reads Redis.
public sealed partial class CachedBasketRepository(
    BasketRepository inner,
    IDistributedCache cache,
    ILogger<CachedBasketRepository> logger) : IBasketRepository
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<CustomerBasket?> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken)
    {
        var cached = await TryGetCachedAsync(userId, cancellationToken);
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
            await TryPopulateAsync(basket, cancellationToken);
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
            await TryPopulateAsync(basket, cancellationToken);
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
            await TryPopulateAsync(basket, cancellationToken);
        }

        return added;
    }

    public async Task SaveAsync(CustomerBasket basket, CancellationToken cancellationToken)
    {
        await inner.SaveAsync(basket, cancellationToken);

        // Postgres has already committed: from here on a cache failure must
        // not turn a successful write into an error (the client would retry
        // a change that actually happened).
        await TryPopulateAsync(basket, cancellationToken);
    }

    // No cache eviction here: a basket idle long enough to be a retention
    // candidate (default 90 days, FR-BSK-02) cannot realistically also be
    // sitting in this cache (CacheDuration is 10 minutes) - the existing TTL
    // already guarantees Redis never outlives what this just deleted from
    // Postgres, so there's nothing to actively invalidate.
    public Task<int> DeleteStaleAsync(DateTimeOffset olderThan, CancellationToken cancellationToken) =>
        inner.DeleteStaleAsync(olderThan, cancellationToken);

    // Only Redis's own failures (connection lost, timed out) count as a
    // miss. Anything else - a serialization bug, the caller's cancellation -
    // still propagates: swallowing every exception would hide real defects
    // behind a quietly cold cache.
    private async Task<string?> TryGetCachedAsync(Guid userId, CancellationToken cancellationToken)
    {
        try
        {
            return await cache.GetStringAsync(CacheKey(userId), cancellationToken);
        }
        catch (Exception ex) when (IsCacheUnavailable(ex))
        {
            LogCacheUnavailable("read", ex.GetType().Name);
            return null;
        }
    }

    private async Task TryPopulateAsync(CustomerBasket basket, CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(ToCacheEntry(basket), JsonOptions);
        var options = new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = CacheDuration };
        try
        {
            await cache.SetStringAsync(CacheKey(basket.UserId), json, options, cancellationToken);
        }
        catch (Exception ex) when (IsCacheUnavailable(ex))
        {
            LogCacheUnavailable("write", ex.GetType().Name);
        }
    }

    // RedisTimeoutException derives from System.TimeoutException, not from
    // RedisException, so it has to be named separately.
    private static bool IsCacheUnavailable(Exception ex) => ex is RedisException or RedisTimeoutException;

    // Only the exception type, not the exception itself: Redis messages carry
    // endpoint and connection-state details (backlog item on NFR-SEC-06), and
    // during an outage this fires on every basket request.
    [LoggerMessage(Level = LogLevel.Warning, Message = "Basket cache {Operation} skipped: Redis unavailable ({ExceptionType}); using PostgreSQL.")]
    private partial void LogCacheUnavailable(string operation, string exceptionType);

    private static string CacheKey(Guid userId) => $"basket:{userId}";

    private static BasketCacheEntry ToCacheEntry(CustomerBasket basket) =>
        new(basket.Id, basket.UserId, basket.Items.Select(i => new BasketCacheItemEntry(i.ProductId, i.Quantity)).ToList(), basket.UpdatedAt);

    private static CustomerBasket ToBasket(BasketCacheEntry entry) =>
        CustomerBasket.FromExisting(entry.Id, entry.UserId, entry.UpdatedAt, entry.Items.Select(i => (i.ProductId, i.Quantity)));
}
