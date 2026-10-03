using System.Text.Json;
using Inventory.Domain;

namespace Inventory.Application.Tests;

public class ReserveStockHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeReservationRepository _repository = new();
    private readonly ReserveStockHandler _handler;

    public ReserveStockHandlerTests()
    {
        var timeProvider = Substitute.For<TimeProvider>();
        timeProvider.GetUtcNow().Returns(Now);
        _handler = new ReserveStockHandler(_repository, timeProvider);
    }

    private Stock AddStock(int quantity)
    {
        var stock = Stock.Create(Guid.CreateVersion7(), quantity, Now);
        _repository.Stocks.Add(stock.ProductId, stock);
        return stock;
    }

    [Fact]
    public async Task HandleAsync_WithEnoughStock_ReservesAndQueuesReservationCreatedInOneCommit()
    {
        var stock = AddStock(5);
        var command = new ReserveStockCommand(Guid.CreateVersion7(), Guid.CreateVersion7(), [new(stock.ProductId, 2)]);

        var outcome = await _handler.HandleAsync(command);

        outcome.ShouldBe(ReserveStockOutcome.Reserved);
        _repository.Commits.ShouldBe(1);
        _repository.Reservations[command.OrderId].Status.ShouldBe(ReservationStatus.Reserved);
        stock.Quantity.ShouldBe(3);
        _repository.ProcessedEventIds.ShouldContain(command.EventId);
        var queued = _repository.Outbox.ShouldHaveSingleItem();
        queued.Type.ShouldBe("reservation.created");
        queued.Key.ShouldBe(command.OrderId.ToString());
        CausationIdOf(queued).ShouldBe(command.EventId);
    }

    [Fact]
    public async Task HandleAsync_WithAShortage_QueuesReservationRejectedAndReservesNothing()
    {
        var stock = AddStock(1);
        var command = new ReserveStockCommand(Guid.CreateVersion7(), Guid.CreateVersion7(), [new(stock.ProductId, 2)]);

        var outcome = await _handler.HandleAsync(command);

        outcome.ShouldBe(ReserveStockOutcome.Rejected);
        _repository.Reservations.ShouldBeEmpty();
        stock.Quantity.ShouldBe(1);
        _repository.ProcessedEventIds.ShouldContain(command.EventId);
        var queued = _repository.Outbox.ShouldHaveSingleItem();
        queued.Type.ShouldBe("reservation.rejected");
        CausationIdOf(queued).ShouldBe(command.EventId);
    }

    // NFR-ARC-04: a redelivered reserve-stock changes nothing and publishes nothing.
    [Fact]
    public async Task HandleAsync_WithAnAlreadyProcessedEventId_DoesNothing()
    {
        var stock = AddStock(5);
        var command = new ReserveStockCommand(Guid.CreateVersion7(), Guid.CreateVersion7(), [new(stock.ProductId, 2)]);
        _repository.ProcessedEventIds.Add(command.EventId);

        var outcome = await _handler.HandleAsync(command);

        outcome.ShouldBe(ReserveStockOutcome.Duplicate);
        _repository.Commits.ShouldBe(0);
        _repository.Outbox.ShouldBeEmpty();
        stock.Quantity.ShouldBe(5);
    }

    // docs/07 "Гонки": Inventory is idempotent by orderId too - one
    // reservation per order even if a second event for it arrives.
    [Fact]
    public async Task HandleAsync_ForAnOrderThatAlreadyHasAReservation_OnlyMarksTheEventProcessed()
    {
        var stock = AddStock(5);
        var orderId = Guid.CreateVersion7();
        await _handler.HandleAsync(new ReserveStockCommand(Guid.CreateVersion7(), orderId, [new(stock.ProductId, 2)]));
        var second = new ReserveStockCommand(Guid.CreateVersion7(), orderId, [new(stock.ProductId, 2)]);

        var outcome = await _handler.HandleAsync(second);

        outcome.ShouldBe(ReserveStockOutcome.AlreadyReserved);
        stock.Quantity.ShouldBe(3);
        _repository.Outbox.Count.ShouldBe(1);
        _repository.ProcessedEventIds.ShouldContain(second.EventId);
    }

    private static Guid CausationIdOf(PendingEvent pendingEvent)
    {
        using var document = JsonDocument.Parse(pendingEvent.Payload);
        return document.RootElement.GetProperty("causationId").GetGuid();
    }
}
