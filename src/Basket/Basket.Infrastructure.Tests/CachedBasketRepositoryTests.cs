using Basket.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Logging.Abstractions;
using StackExchange.Redis;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace Basket.Infrastructure.Tests;

// Real Postgres and real Redis (Testcontainers), not fakes for either side -
// this is specifically what exercises the cache-aside wiring (serialization
// round-trip, the actual StackExchangeRedis client, actual SQL), which a
// mocked IDistributedCache or in-memory Postgres would not.
public sealed class CachedBasketRepositoryTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 9, 24, 12, 0, 0, TimeSpan.Zero);

    // NFR-REL-03: once the client has noticed Redis is gone, a basket call
    // must not sit out the client's default 5 s timeout. 3 s is the Postgres
    // round-trip plus a wide margin, and still fails the test if the client
    // ever falls back to the 5 s default.
    private static readonly TimeSpan OutageTimeout = TimeSpan.FromSeconds(3);

    // The very first connect attempt to a Redis that was never up is not
    // fail-fast: measured ~2.1 s on Windows against a closed port despite
    // ConnectTimeout = 1 s (the OS retries the refused connect). It happens
    // once per process, so this bound only guards against a hang.
    private static readonly TimeSpan FirstConnectTimeout = TimeSpan.FromSeconds(10);

    // A hung Redis (connected, silent) costs one 1 s timeout per cache call,
    // and a cache-miss read makes two (read, then populate): ~2 s plus
    // Postgres. 4 s still fails if either call fell back to the 5 s default.
    private static readonly TimeSpan HungTimeout = TimeSpan.FromSeconds(4);

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();
    private readonly RedisContainer _redis = new RedisBuilder("redis:8-alpine").Build();
    private RedisCache _cache = null!;

    public async Task InitializeAsync()
    {
        await Task.WhenAll(_postgres.StartAsync(), _redis.StartAsync());

        await using var context = CreateDbContext();
        await context.Database.MigrateAsync();

        _cache = CreateCache(_redis.GetConnectionString());
    }

    // Same client configuration as production (AddBasketInfrastructure), so
    // the outage tests below exercise the real fail-fast settings.
    private static RedisCache CreateCache(string connectionString) =>
        new(new RedisCacheOptions { ConfigurationOptions = BasketRedisConfiguration.Create(connectionString) });

    // StopAsync returns before the client has necessarily seen the closed
    // socket; until it does, a call can still take the full 1 s timeout.
    // Probing until the client fails fast ("no connection available") makes
    // the outage tests measure the fail-fast path, not the race (code-reviewer,
    // MEDIUM: otherwise flaky against the 3 s bound on a slow runner).
    private async Task StopRedisAndWaitUntilClientNoticesAsync()
    {
        await _redis.StopAsync();
        for (var attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                await _cache.GetStringAsync("probe");
            }
            catch (RedisConnectionException)
            {
                return;
            }
            catch (RedisTimeoutException)
            {
                // Not noticed yet - try again.
            }
        }

        throw new InvalidOperationException("Redis client never noticed the stopped container.");
    }

    public async Task DisposeAsync()
    {
        _cache?.Dispose();
        await _postgres.DisposeAsync();
        await _redis.DisposeAsync();
    }

    private BasketDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<BasketDbContext>().UseNpgsql(_postgres.GetConnectionString()).UseSnakeCaseNamingConvention().Options);

    private CachedBasketRepository CreateRepository(BasketDbContext context) => CreateRepository(context, _cache);

    private static CachedBasketRepository CreateRepository(BasketDbContext context, IDistributedCache cache) =>
        new(new BasketRepository(context), cache, NullLogger<CachedBasketRepository>.Instance);

    [Fact]
    public async Task GetByUserIdAsync_OnCacheMiss_FallsThroughToPostgresAndPopulatesCache()
    {
        var userId = Guid.CreateVersion7();
        var productId = Guid.CreateVersion7();

        await using (var seedContext = CreateDbContext())
        {
            var basket = CustomerBasket.CreateEmpty(userId, Now);
            basket.AddItem(productId, 4, Now);
            seedContext.Baskets.Add(basket);
            await seedContext.SaveChangesAsync();
        }

        await using var context = CreateDbContext();
        var repository = CreateRepository(context);

        var result = await repository.GetByUserIdAsync(userId, CancellationToken.None);
        result.ShouldNotBeNull();
        result.Items.Single().Quantity.ShouldBe(4);

        // Second call must not need Postgres at all - prove it by pointing
        // this repository at a fresh, empty database and confirming it still
        // finds the basket (only Redis could be the source now).
        await using var emptyContext = CreateDbContext();
        var repositoryOverEmptyDb = CreateRepository(emptyContext);
        var cachedResult = await repositoryOverEmptyDb.GetByUserIdAsync(userId, CancellationToken.None);

        cachedResult.ShouldNotBeNull();
        cachedResult.Items.Single().ProductId.ShouldBe(productId);
        cachedResult.Items.Single().Quantity.ShouldBe(4);
    }

    [Fact]
    public async Task AddAsync_PopulatesCacheImmediately()
    {
        var userId = Guid.CreateVersion7();
        var basket = CustomerBasket.CreateEmpty(userId, Now);

        await using var context = CreateDbContext();
        var repository = CreateRepository(context);
        (await repository.AddAsync(basket, CancellationToken.None)).ShouldBeTrue();

        // A repository over a different (unmigrated, unusable) DbContext
        // would fail loudly if it ever touched Postgres - reaching the
        // basket here can only mean the write-through into Redis worked.
        await using var brokenContext = new BasketDbContext(
            new DbContextOptionsBuilder<BasketDbContext>().UseNpgsql("Host=127.0.0.1;Port=1;Database=unreachable").Options);
        var repositoryOverBrokenDb = CreateRepository(brokenContext);

        var result = await repositoryOverBrokenDb.GetByUserIdAsync(userId, CancellationToken.None);
        result.ShouldNotBeNull();
        result.Id.ShouldBe(basket.Id);
    }

    [Fact]
    public async Task SaveAsync_UpdatesTheCachedValue()
    {
        var userId = Guid.CreateVersion7();
        var productId = Guid.CreateVersion7();
        var basket = CustomerBasket.CreateEmpty(userId, Now);

        await using var context = CreateDbContext();
        var repository = CreateRepository(context);
        await repository.AddAsync(basket, CancellationToken.None);

        basket.AddItem(productId, 2, Now);
        await repository.SaveAsync(basket, CancellationToken.None);

        var result = await repository.GetByUserIdAsync(userId, CancellationToken.None);
        result!.Items.Single().Quantity.ShouldBe(2);
    }

    // code-reviewer CRITICAL finding, regression guard for the fix: this is
    // the exact bug scenario that used to lose data silently - warm the
    // cache via one request's DbContext (AddAsync's write-through), then
    // read+mutate+save via a SECOND, independent DbContext-backed
    // repository, exactly as two real HTTP requests would. Postgres,
    // checked directly (bypassing the repository/cache entirely), must
    // reflect the write - GetByUserIdAsync's cache-hit path must never be
    // the thing a write handler mutates and saves.
    [Fact]
    public async Task GetTrackedByUserIdAsync_ThenSaveAsync_PersistsToPostgresEvenWhenCacheIsWarm()
    {
        var userId = Guid.CreateVersion7();
        var productId = Guid.CreateVersion7();

        await using (var firstRequestContext = CreateDbContext())
        {
            var firstRepository = CreateRepository(firstRequestContext);
            await firstRepository.AddAsync(CustomerBasket.CreateEmpty(userId, Now), CancellationToken.None);
        }

        // A second, independent request: its own fresh DbContext, exactly
        // what DI would hand a new HTTP request.
        await using var secondRequestContext = CreateDbContext();
        var secondRepository = CreateRepository(secondRequestContext);
        var tracked = await secondRepository.GetTrackedByUserIdAsync(userId, CancellationToken.None);
        tracked.ShouldNotBeNull();
        tracked.AddItem(productId, 5, Now);
        await secondRepository.SaveAsync(tracked, CancellationToken.None);

        await using var verifyContext = CreateDbContext();
        var persisted = await verifyContext.Baskets.SingleAsync(b => b.UserId == userId);
        persisted.Items.ShouldHaveSingleItem();
        persisted.Items.Single().Quantity.ShouldBe(5);
    }

    // Plants a deliberately different snapshot directly in Redis (bypassing
    // the repository), simulating a cache holding stale data - proves
    // GetTrackedByUserIdAsync ignores it entirely and reads Postgres, which
    // is the whole point of the split (GetByUserIdAsync is the one allowed
    // to trust the cache; this one never is).
    [Fact]
    public async Task GetTrackedByUserIdAsync_IgnoresAStaleCacheEntry()
    {
        var userId = Guid.CreateVersion7();
        var postgresProductId = Guid.CreateVersion7();

        await using (var seedContext = CreateDbContext())
        {
            var basket = CustomerBasket.CreateEmpty(userId, Now);
            basket.AddItem(postgresProductId, 1, Now);
            seedContext.Baskets.Add(basket);
            await seedContext.SaveChangesAsync();
        }

        var staleJson = $$"""
            {"id":"{{Guid.CreateVersion7()}}","userId":"{{userId}}","items":[{"productId":"{{Guid.CreateVersion7()}}","quantity":99}],"updatedAt":"{{Now:O}}"}
            """;
        await _cache.SetStringAsync($"basket:{userId}", staleJson, CancellationToken.None);

        await using var context = CreateDbContext();
        var repository = CreateRepository(context);
        var result = await repository.GetTrackedByUserIdAsync(userId, CancellationToken.None);

        result.ShouldNotBeNull();
        result.Items.Single().ProductId.ShouldBe(postgresProductId);
        result.Items.Single().Quantity.ShouldBe(1);
    }

    // NFR-REL-03, Redis outage. Realistic shape: the client has already
    // connected and the cache is warm, then the Redis container goes away.
    // Postgres is still up, so the read must still succeed - and quickly
    // (WaitAsync(OutageTimeout) fails the test if it sits out a 5 s timeout).
    [Fact]
    public async Task GetByUserIdAsync_WhenRedisIsDown_FallsThroughToPostgres()
    {
        var userId = Guid.CreateVersion7();
        var productId = Guid.CreateVersion7();

        await using (var warmUpContext = CreateDbContext())
        {
            var warmUpRepository = CreateRepository(warmUpContext);
            var basket = CustomerBasket.CreateEmpty(userId, Now);
            basket.AddItem(productId, 3, Now);
            await warmUpRepository.AddAsync(basket, CancellationToken.None);
        }

        await StopRedisAndWaitUntilClientNoticesAsync();

        await using var context = CreateDbContext();
        var repository = CreateRepository(context);
        var result = await repository.GetByUserIdAsync(userId, CancellationToken.None).WaitAsync(OutageTimeout);

        result.ShouldNotBeNull();
        result.Items.Single().ProductId.ShouldBe(productId);
        result.Items.Single().Quantity.ShouldBe(3);
    }

    // Same outage, write path: Postgres is the source of truth, so a change
    // must be persisted AND reported as success - a cache that can't be
    // refreshed must not turn an already-committed write into an error for
    // the client (who would then retry a change that actually happened).
    [Fact]
    public async Task GetTrackedThenSaveAsync_WhenRedisIsDown_PersistsToPostgresWithoutThrowing()
    {
        var userId = Guid.CreateVersion7();
        var productId = Guid.CreateVersion7();

        await using (var warmUpContext = CreateDbContext())
        {
            var warmUpRepository = CreateRepository(warmUpContext);
            await warmUpRepository.AddAsync(CustomerBasket.CreateEmpty(userId, Now), CancellationToken.None);
        }

        await StopRedisAndWaitUntilClientNoticesAsync();

        await using var context = CreateDbContext();
        var repository = CreateRepository(context);
        var tracked = await repository.GetTrackedByUserIdAsync(userId, CancellationToken.None).WaitAsync(OutageTimeout);
        tracked.ShouldNotBeNull();
        tracked.AddItem(productId, 2, Now);
        await repository.SaveAsync(tracked, CancellationToken.None).WaitAsync(OutageTimeout);

        await using var verifyContext = CreateDbContext();
        var persisted = await verifyContext.Baskets.SingleAsync(b => b.UserId == userId);
        persisted.Items.Single().Quantity.ShouldBe(2);
    }

    // NFR-REL-03, the other outage shape: Redis was never reachable (down
    // when Basket.Api started). AbortOnConnectFail=false means the first call
    // spends one bounded connect attempt instead of throwing; every call
    // still has to fall through to Postgres, including the create path.
    [Fact]
    public async Task AddThenGetByUserIdAsync_WhenRedisWasNeverReachable_UsesPostgres()
    {
        var userId = Guid.CreateVersion7();
        using var unreachableCache = CreateCache("127.0.0.1:1");

        await using var context = CreateDbContext();
        var repository = CreateRepository(context, unreachableCache);
        (await repository.AddAsync(CustomerBasket.CreateEmpty(userId, Now), CancellationToken.None).WaitAsync(FirstConnectTimeout))
            .ShouldBeTrue();

        await using var readContext = CreateDbContext();
        var readRepository = CreateRepository(readContext, unreachableCache);
        var result = await readRepository.GetByUserIdAsync(userId, CancellationToken.None).WaitAsync(OutageTimeout);

        result.ShouldNotBeNull();
        result.UserId.ShouldBe(userId);
    }

    // NFR-REL-03, the third outage shape: Redis is connected but silent
    // (docker pause - socket open, no replies), so nothing fails fast and
    // each cache call waits out the 1 s timeout. Then Redis comes back on
    // the same port, and the cache must start working again without a
    // restart (code-reviewer, MEDIUM: recovery was promised, not tested).
    [Fact]
    public async Task GetByUserIdAsync_WhenRedisHangs_FallsThroughAndRecoversAfterwards()
    {
        var userId = Guid.CreateVersion7();
        await using (var warmUpContext = CreateDbContext())
        {
            await CreateRepository(warmUpContext).AddAsync(CustomerBasket.CreateEmpty(userId, Now), CancellationToken.None);
        }

        await _redis.PauseAsync();
        await using (var context = CreateDbContext())
        {
            var result = await CreateRepository(context).GetByUserIdAsync(userId, CancellationToken.None).WaitAsync(HungTimeout);
            result.ShouldNotBeNull();
        }

        await _redis.UnpauseAsync();
        await WaitUntilCacheServesAsync(userId);
    }

    // Recovery is reached when a write-through lands in Redis again: proved
    // the same way as AddAsync_PopulatesCacheImmediately, by reading through
    // a repository whose Postgres is unreachable. Polled, because the client
    // reconnects on its own schedule after the pause.
    private async Task WaitUntilCacheServesAsync(Guid userId)
    {
        await using var brokenContext = new BasketDbContext(
            new DbContextOptionsBuilder<BasketDbContext>().UseNpgsql("Host=127.0.0.1;Port=1;Database=unreachable").Options);
        for (var attempt = 0; attempt < 20; attempt++)
        {
            await Task.Delay(500);
            try
            {
                // The pre-pause entry is still in Redis - remove it, or its
                // presence would "prove" a write-through that never happened.
                await _cache.RemoveAsync($"basket:{userId}");
            }
            catch (Exception ex) when (ex is RedisException or RedisTimeoutException)
            {
                continue;
            }

            await using (var context = CreateDbContext())
            {
                var repository = CreateRepository(context);
                var tracked = await repository.GetTrackedByUserIdAsync(userId, CancellationToken.None);
                await repository.SaveAsync(tracked!, CancellationToken.None);
            }

            var fromCacheOnly = await CreateRepository(brokenContext).GetByUserIdAsync(userId, CancellationToken.None);
            fromCacheOnly.ShouldNotBeNull();
            return;
        }

        throw new InvalidOperationException("Cache did not recover after Redis was unpaused.");
    }

    // A caller's own cancellation is not a cache failure: it must still
    // propagate, not be swallowed as a "miss" and carry on into Postgres.
    [Fact]
    public async Task GetByUserIdAsync_WhenCallerCancels_Throws()
    {
        await using var context = CreateDbContext();
        var repository = CreateRepository(context);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(
            () => repository.GetByUserIdAsync(Guid.CreateVersion7(), cancelled.Token));
    }

    [Fact]
    public async Task DeleteStaleAsync_DelegatesToPostgres()
    {
        var userId = Guid.CreateVersion7();

        await using (var seedContext = CreateDbContext())
        {
            seedContext.Baskets.Add(CustomerBasket.CreateEmpty(userId, Now.AddDays(-91)));
            await seedContext.SaveChangesAsync();
        }

        await using var context = CreateDbContext();
        var repository = CreateRepository(context);
        var deletedCount = await repository.DeleteStaleAsync(Now.AddDays(-90), CancellationToken.None);

        deletedCount.ShouldBe(1);
        await using var verifyContext = CreateDbContext();
        (await verifyContext.Baskets.AnyAsync(b => b.UserId == userId)).ShouldBeFalse();
    }
}
