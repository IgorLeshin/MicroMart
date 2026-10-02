using BuildingBlocks.Messaging;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Payment.Application;
using Payment.Domain;

namespace Payment.Infrastructure.Tests;

public sealed class PaymentRepositoryTests : PostgresIntegrationTestBase
{
    private static readonly DateTimeOffset Now = new(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly Money Amount = Money.Create(12.50m, "EUR");

    private async Task<OrderPayment> SaveAsync(OrderPayment payment)
    {
        await using var context = CreateContext();
        var repository = new PaymentRepository(context);
        repository.Add(payment);
        await repository.SaveChangesAsync(CancellationToken.None);
        return payment;
    }

    [Fact]
    public async Task SavedPayment_ReadsBackWithAmountStatusAndReason()
    {
        var saved = await SaveAsync(OrderPayment.Failed(Guid.CreateVersion7(), Amount, PaymentFailureReason.ProviderTimeout, Now));

        await using var context = CreateContext();
        var loaded = await new PaymentRepository(context).GetByOrderIdAsync(saved.OrderId, CancellationToken.None);

        loaded.ShouldNotBeNull();
        loaded.Id.ShouldBe(saved.Id);
        loaded.Amount.ShouldBe(Amount);
        loaded.Status.ShouldBe(PaymentStatus.Failed);
        loaded.FailureReason.ShouldBe(PaymentFailureReason.ProviderTimeout);
        loaded.CreatedAt.ShouldBe(Now);
    }

    [Fact]
    public async Task GetByOrderIdAsync_ForAnOrderWithoutAPayment_ReturnsNull()
    {
        await using var context = CreateContext();

        (await new PaymentRepository(context).GetByOrderIdAsync(Guid.CreateVersion7(), CancellationToken.None)).ShouldBeNull();
    }

    // docs/07: two consumers charging one order - the unique index stops
    // the second payment, whatever the application checked before.
    [Fact]
    public async Task SecondPaymentForTheSameOrder_IsRejectedByTheDatabase()
    {
        var orderId = Guid.CreateVersion7();
        await SaveAsync(OrderPayment.Succeeded(orderId, Amount, Now));

        await Should.ThrowAsync<DbUpdateException>(() => SaveAsync(OrderPayment.Succeeded(orderId, Amount, Now)));
    }

    [Fact]
    public async Task MarkRefunded_IsPersisted()
    {
        var saved = await SaveAsync(OrderPayment.Succeeded(Guid.CreateVersion7(), Amount, Now));

        await using (var context = CreateContext())
        {
            var repository = new PaymentRepository(context);
            var payment = await repository.GetByOrderIdAsync(saved.OrderId, CancellationToken.None);
            payment!.MarkRefunded(Now.AddMinutes(1));
            await repository.SaveChangesAsync(CancellationToken.None);
        }

        await using var check = CreateContext();
        var reloaded = await new PaymentRepository(check).GetByOrderIdAsync(saved.OrderId, CancellationToken.None);
        reloaded!.Status.ShouldBe(PaymentStatus.Refunded);
        reloaded.UpdatedAt.ShouldBe(Now.AddMinutes(1));
    }

    // xmin: two refunds of one payment read the same version; the second
    // UPDATE matches no row (the consumer then retries and finds Refunded).
    [Fact]
    public async Task ConcurrentRefunds_TheSecondSaveFailsWithAConcurrencyConflict()
    {
        var saved = await SaveAsync(OrderPayment.Succeeded(Guid.CreateVersion7(), Amount, Now));
        await using var firstContext = CreateContext();
        await using var secondContext = CreateContext();
        var first = new PaymentRepository(firstContext);
        var second = new PaymentRepository(secondContext);
        var firstCopy = await first.GetByOrderIdAsync(saved.OrderId, CancellationToken.None);
        var secondCopy = await second.GetByOrderIdAsync(saved.OrderId, CancellationToken.None);

        firstCopy!.MarkRefunded(Now);
        await first.SaveChangesAsync(CancellationToken.None);
        secondCopy!.MarkRefunded(Now);

        await Should.ThrowAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync(CancellationToken.None));
    }

    // The whole charge through the real repository: payment, outbox row and
    // processed_messages row land in one save (NFR-ARC-03/04).
    [Fact]
    public async Task ChargePaymentHandler_PersistsPaymentOutboxRowAndProcessedMessageTogether()
    {
        var provider = Substitute.For<IPaymentProvider>();
        provider.ChargeAsync(default, default!, default).ReturnsForAnyArgs(ChargeOutcome.Approved);
        var command = new ChargePaymentCommand(Guid.CreateVersion7(), Guid.CreateVersion7(), Amount);

        await using (var context = CreateContext())
        {
            var handler = new ChargePaymentHandler(new PaymentRepository(context), provider, TimeProvider.System);
            (await handler.HandleAsync(command)).ShouldBe(ChargePaymentOutcome.Succeeded);
        }

        await using var check = CreateContext();
        var repository = new PaymentRepository(check);
        (await repository.GetByOrderIdAsync(command.OrderId, CancellationToken.None))!.Status.ShouldBe(PaymentStatus.Succeeded);
        (await repository.IsProcessedAsync(command.EventId, CancellationToken.None)).ShouldBeTrue();
        var outbox = await check.Set<OutboxMessage>().AsNoTracking().ToListAsync();
        var row = outbox.ShouldHaveSingleItem();
        row.Type.ShouldBe(PaymentEvents.SucceededType);
        row.Key.ShouldBe(command.OrderId.ToString());
        row.ProcessedAt.ShouldBeNull();
    }
}
