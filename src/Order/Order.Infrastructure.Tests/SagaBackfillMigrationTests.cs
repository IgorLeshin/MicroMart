using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Order.Domain;

namespace Order.Infrastructure.Tests;

// docs/07 "Transition from choreography": AddOrderSagas gives every order still in flight the
// saga the orchestrator would have given it; final orders get none.
public sealed class SagaBackfillMigrationTests : PostgresIntegrationTestBase
{
    private const string BeforeSagas = "20261002100351_AddSagaStateAndProcessedMessages";

    private static readonly DateTimeOffset CreatedAt = new(2026, 10, 2, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task InFlightOrdersGetASaga_FinalOrdersDoNot()
    {
        await using (var context = CreateContext())
        {
            await context.GetService<IMigrator>().MigrateAsync(BeforeSagas);
        }

        var created = OrderIn(OrderStatus.Created);
        var confirmed = OrderIn(OrderStatus.Confirmed);
        var paid = OrderIn(OrderStatus.Paid);
        var cancelled = OrderIn(OrderStatus.Cancelled);
        var completed = OrderIn(OrderStatus.Completed);
        await using (var context = CreateContext())
        {
            context.Orders.AddRange(created, confirmed, paid, cancelled, completed);
            await context.SaveChangesAsync();
        }

        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync();
        }

        await using var verify = CreateContext();
        var sagas = await verify.Sagas.AsNoTracking().ToDictionaryAsync(s => s.OrderId);
        sagas.Count.ShouldBe(3);
        sagas[created.Id].State.ShouldBe(SagaState.Reserving);
        sagas[confirmed.Id].State.ShouldBe(SagaState.Charging);
        sagas[paid.Id].State.ShouldBe(SagaState.Paid);
        sagas[created.Id].CreatedAt.ShouldBe(CreatedAt);
        sagas.Values.ShouldAllBe(s => !s.ReleasePending && !s.RefundPending);
    }

    private static CustomerOrder OrderIn(OrderStatus status)
    {
        var order = CustomerOrder.Create(
            Guid.CreateVersion7(), [new OrderItem(Guid.CreateVersion7(), "Widget", 1, Money.Create(10m, "EUR"))], CreatedAt);
        if (status is OrderStatus.Confirmed or OrderStatus.Paid or OrderStatus.Completed)
        {
            order.Confirm();
        }

        if (status is OrderStatus.Paid or OrderStatus.Completed)
        {
            order.MarkPaid();
        }

        if (status is OrderStatus.Completed)
        {
            order.Complete();
        }

        if (status is OrderStatus.Cancelled)
        {
            order.Cancel(CancellationReason.CustomerRequest);
        }

        return order;
    }
}
