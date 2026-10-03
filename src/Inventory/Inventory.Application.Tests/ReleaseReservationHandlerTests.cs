using Inventory.Domain;

namespace Inventory.Application.Tests;

public class ReleaseReservationHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeReservationRepository _repository = new();
    private readonly ReleaseReservationHandler _handler;

    public ReleaseReservationHandlerTests()
    {
        var timeProvider = Substitute.For<TimeProvider>();
        timeProvider.GetUtcNow().Returns(Now);
        _handler = new ReleaseReservationHandler(_repository, timeProvider);
    }

    private (Stock Stock, Guid OrderId) Reserve(int onHand, int reserved)
    {
        var stock = Stock.Create(Guid.CreateVersion7(), onHand, Now);
        _repository.Stocks.Add(stock.ProductId, stock);
        var orderId = Guid.CreateVersion7();
        var reservation = Reservation.TryReserve(orderId, [new(stock.ProductId, reserved)], _repository.Stocks, Now).Reservation!;
        _repository.Reservations.Add(orderId, reservation);
        return (stock, orderId);
    }

    [Fact]
    public async Task HandleAsync_WithAHeldReservation_ReturnsStockAndMarksTheEventProcessed()
    {
        var (stock, orderId) = Reserve(onHand: 5, reserved: 2);
        var command = new ReleaseReservationCommand(Guid.CreateVersion7(), orderId);

        var outcome = await _handler.HandleAsync(command);

        outcome.ShouldBe(ReleaseReservationOutcome.Released);
        stock.Quantity.ShouldBe(5);
        _repository.Reservations[orderId].Status.ShouldBe(ReservationStatus.Released);
        _repository.ProcessedEventIds.ShouldContain(command.EventId);
        _repository.Commits.ShouldBe(1);
        var answer = _repository.Outbox.ShouldHaveSingleItem();
        answer.Type.ShouldBe("reservation.released");
        answer.Key.ShouldBe(orderId.ToString());
        answer.Payload.ShouldContain("\"outcome\":\"Released\"");
        answer.Payload.ShouldContain($"\"causationId\":\"{command.EventId}\"");
    }

    // The orchestrator sends release-reservation while the reservation's fate
    // may still be unknown (docs/07 races) - with nothing held, the answer is
    // still reservation.released, NothingToRelease.
    [Fact]
    public async Task HandleAsync_WithNoReservation_AnswersNothingToRelease()
    {
        var command = new ReleaseReservationCommand(Guid.CreateVersion7(), Guid.CreateVersion7());

        var outcome = await _handler.HandleAsync(command);

        outcome.ShouldBe(ReleaseReservationOutcome.NothingToRelease);
        _repository.ProcessedEventIds.ShouldContain(command.EventId);
        _repository.Outbox.ShouldHaveSingleItem().Payload.ShouldContain("\"outcome\":\"NothingToRelease\"");
    }

    [Fact]
    public async Task HandleAsync_WithAnAlreadyReleasedReservation_DoesNotReturnStockTwice()
    {
        var (stock, orderId) = Reserve(onHand: 5, reserved: 2);
        await _handler.HandleAsync(new ReleaseReservationCommand(Guid.CreateVersion7(), orderId));

        var outcome = await _handler.HandleAsync(new ReleaseReservationCommand(Guid.CreateVersion7(), orderId));

        outcome.ShouldBe(ReleaseReservationOutcome.NothingToRelease);
        stock.Quantity.ShouldBe(5);
    }

    [Fact]
    public async Task HandleAsync_WithAnAlreadyProcessedEventId_DoesNothing()
    {
        var (stock, orderId) = Reserve(onHand: 5, reserved: 2);
        var command = new ReleaseReservationCommand(Guid.CreateVersion7(), orderId);
        _repository.ProcessedEventIds.Add(command.EventId);

        var outcome = await _handler.HandleAsync(command);

        outcome.ShouldBe(ReleaseReservationOutcome.Duplicate);
        stock.Quantity.ShouldBe(3);
        _repository.Commits.ShouldBe(0);
        _repository.Outbox.ShouldBeEmpty();
    }
}
