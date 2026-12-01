using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Order.Application;
using Order.Domain;

namespace Order.Infrastructure.Tests;

// FR-ORD-07 and docs/07 timeouts, one sweep at a time (SweepOnceAsync):
// overdue sagas are cancelled, stuck compensations are only logged, and a
// failing sweep never takes the host down.
public sealed class SagaDeadlineServiceTests : PostgresIntegrationTestBase
{
    private readonly ListLogger<SagaDeadlineService> _log = new();

    private ServiceProvider BuildServices() =>
        new ServiceCollection()
            .AddDbContext<OrderDbContext>(options => options.UseNpgsql(ConnectionString).UseSnakeCaseNamingConvention())
            .AddScoped<IOrderRepository, OrderRepository>()
            .AddScoped<OrderTransitionRunner>()
            .AddScoped<ExpireOverdueOrdersHandler>()
            .AddSingleton(TimeProvider.System)
            .AddSingleton(new SagaOptions(TimeSpan.FromMinutes(5)))
            .BuildServiceProvider();

    private SagaDeadlineService Service(IServiceProvider services) =>
        new(services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System, TimeSpan.FromSeconds(15), _log);

    private async Task<Guid> SeedAsync(DateTimeOffset createdAt)
    {
        var order = CustomerOrder.Create(
            Guid.CreateVersion7(), [new OrderItem(Guid.CreateVersion7(), "Widget", 1, Money.Create(10m, "EUR"))], createdAt);
        await using var context = CreateContext();
        await new OrderRepository(context).AddAsync(order, OrderSaga.Start(order.Id, createdAt).Saga, [], Guid.CreateVersion7(), createdAt, CancellationToken.None);
        return order.Id;
    }

    [Fact]
    public async Task ASweep_CancelsOverdueSagasAndLogsTheCount()
    {
        var overdue = await SeedAsync(DateTimeOffset.UtcNow.AddHours(-1));
        await using var services = BuildServices();

        await Service(services).SweepOnceAsync(CancellationToken.None);

        await using var context = CreateContext();
        (await context.Sagas.SingleAsync(s => s.OrderId == overdue)).State.ShouldBe(SagaState.Compensating);
        _log.Entries.ShouldContain(e => e.Level == LogLevel.Information && e.Message.Contains("1 overdue order"));
    }

    // Cancelled long ago and never confirmed: visible as a Warning - once,
    // not on every sweep (security review, step 10) - and left Compensating
    // (nothing retries a compensation).
    [Fact]
    public async Task AStuckCompensation_IsLoggedOnceAndNotTouched()
    {
        var stuck = await SeedAsync(DateTimeOffset.UtcNow.AddHours(-2));
        await using var services = BuildServices();
        var service = Service(services);
        await service.SweepOnceAsync(CancellationToken.None);
        await using (var context = CreateContext())
        {
            await context.Sagas.Where(s => s.OrderId == stuck)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.UpdatedAt, DateTimeOffset.UtcNow.AddHours(-1)));
        }

        _log.Entries.Clear();
        await service.SweepOnceAsync(CancellationToken.None);
        await service.SweepOnceAsync(CancellationToken.None);

        var warning = _log.Entries.ShouldHaveSingleItem();
        warning.Level.ShouldBe(LogLevel.Warning);
        warning.Message.ShouldContain(stuck.ToString());
        await using var verify = CreateContext();
        (await verify.Sagas.SingleAsync(s => s.OrderId == stuck)).State.ShouldBe(SagaState.Compensating);
    }

    [Fact]
    public async Task AFailingSweep_IsLoggedAndDoesNotThrow()
    {
        await using var broken = new ServiceCollection().BuildServiceProvider();

        await Service(broken).SweepOnceAsync(CancellationToken.None);

        _log.Entries.ShouldHaveSingleItem().Level.ShouldBe(LogLevel.Error);
    }
}
