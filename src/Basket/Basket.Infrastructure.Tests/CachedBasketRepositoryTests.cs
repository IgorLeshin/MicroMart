using Basket.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.StackExchangeRedis;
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

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();
    private readonly RedisContainer _redis = new RedisBuilder("redis:8-alpine").Build();
    private IDistributedCache _cache = null!;

    public async Task InitializeAsync()
    {
        await Task.WhenAll(_postgres.StartAsync(), _redis.StartAsync());

        await using var context = CreateDbContext();
        await context.Database.MigrateAsync();

        _cache = new RedisCache(new RedisCacheOptions { Configuration = _redis.GetConnectionString() });
    }

    public async Task DisposeAsync()
    {
        await _postgres.DisposeAsync();
        await _redis.DisposeAsync();
    }

    private BasketDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<BasketDbContext>().UseNpgsql(_postgres.GetConnectionString()).UseSnakeCaseNamingConvention().Options);

    private CachedBasketRepository CreateRepository(BasketDbContext context) => new(new BasketRepository(context), _cache);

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
