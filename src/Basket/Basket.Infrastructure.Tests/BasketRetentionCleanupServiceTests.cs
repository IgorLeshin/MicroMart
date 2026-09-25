using Basket.Application;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Basket.Infrastructure.Tests;

public sealed class BasketRetentionCleanupServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task RunOnceAsync_DeletesBasketsOlderThanTheConfiguredRetentionPeriod()
    {
        var repository = Substitute.For<IBasketRepository>();
        repository.DeleteStaleAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(3);
        var service = CreateService(repository, retentionPeriod: TimeSpan.FromDays(90));

        await service.RunOnceAsync(CancellationToken.None);

        await repository.Received(1).DeleteStaleAsync(Now.AddDays(-90), CancellationToken.None);
    }

    [Fact]
    public async Task RunOnceAsync_UsesTheConfiguredRetentionPeriod_NotAHardcodedOne()
    {
        var repository = Substitute.For<IBasketRepository>();
        repository.DeleteStaleAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(0);
        var service = CreateService(repository, retentionPeriod: TimeSpan.FromDays(30));

        await service.RunOnceAsync(CancellationToken.None);

        await repository.Received(1).DeleteStaleAsync(Now.AddDays(-30), CancellationToken.None);
    }

    [Fact]
    public async Task RunOnceAsync_ResolvesTheRepositoryFromAFreshScope()
    {
        // A background service outlives any single request's DI scope - it
        // must create its own scope per run, not capture a repository
        // instance at construction time (which would hold a disposed
        // scoped DbContext by the time the timer fires).
        var repository = Substitute.For<IBasketRepository>();
        repository.DeleteStaleAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(0);
        var services = new ServiceCollection();
        services.AddScoped<IBasketRepository>(_ => repository);
        await using var provider = services.BuildServiceProvider();
        var service = new BasketRetentionCleanupService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            new FixedTimeProvider(Now),
            TimeSpan.FromDays(90),
            TimeSpan.FromHours(24),
            NullLogger<BasketRetentionCleanupService>.Instance);

        await service.RunOnceAsync(CancellationToken.None);
        await service.RunOnceAsync(CancellationToken.None);

        await repository.Received(2).DeleteStaleAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    private static BasketRetentionCleanupService CreateService(IBasketRepository repository, TimeSpan retentionPeriod)
    {
        var services = new ServiceCollection();
        services.AddSingleton(repository);
        var provider = services.BuildServiceProvider();
        return new BasketRetentionCleanupService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            new FixedTimeProvider(Now),
            retentionPeriod,
            TimeSpan.FromHours(24),
            NullLogger<BasketRetentionCleanupService>.Instance);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
