using Inventory.Application;
using Inventory.Domain;

namespace Inventory.Infrastructure.Tests;

// docs/06: both sides of every Inventory event are checked against the
// published schemas - the fixtures the parsers are tested on (consumed
// events) and what InventoryEvents actually builds (published events).
public sealed class EventContractTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ReserveStockParserFixture_MatchesTheSchema() =>
        ContractSchema.ShouldMatch("reserve-stock.v1.json", ReserveStockCommandParserTests.Payload);

    [Fact]
    public void ReleaseReservationParserFixture_MatchesTheSchema() =>
        ContractSchema.ShouldMatch("release-reservation.v1.json", ReleaseReservationCommandParserTests.Payload);

    [Fact]
    public void ReservationCreated_MatchesTheSchema()
    {
        var stock = Stock.Create(Guid.CreateVersion7(), 5, Now);
        var stocks = new Dictionary<Guid, Stock> { [stock.ProductId] = stock };
        var reservation = Reservation.TryReserve(Guid.CreateVersion7(), [new(stock.ProductId, 2)], stocks, Now).Reservation!;

        var pending = InventoryEvents.ReservationCreated(reservation, Guid.CreateVersion7(), Now);

        ContractSchema.ShouldMatch("reservation.created.v1.json", pending.Payload);
    }

    [Fact]
    public void ReservationRejected_MatchesTheSchema()
    {
        var pending = InventoryEvents.ReservationRejected(
            Guid.CreateVersion7(), [new StockShortage(Guid.CreateVersion7(), 3, 0)], Guid.CreateVersion7(), Now);

        ContractSchema.ShouldMatch("reservation.rejected.v1.json", pending.Payload);
    }

    [Theory]
    [InlineData(ReleaseReservationOutcome.Released)]
    [InlineData(ReleaseReservationOutcome.NothingToRelease)]
    public void ReservationReleased_MatchesTheSchema(ReleaseReservationOutcome outcome)
    {
        var pending = InventoryEvents.ReservationReleased(Guid.CreateVersion7(), outcome, Guid.CreateVersion7(), Now);

        ContractSchema.ShouldMatch("reservation.released.v1.json", pending.Payload);
    }

    // The relay leaves a type with no topic unpublished forever (only a log
    // line) - this catches a new event type added without its topic.
    [Theory]
    [InlineData(InventoryEvents.ReservationCreatedType)]
    [InlineData(InventoryEvents.ReservationRejectedType)]
    [InlineData(InventoryEvents.ReservationReleasedType)]
    public void EveryPublishedType_HasATopic(string eventType) =>
        InventoryEventTopics.ByEventType[eventType].ShouldBe("inventory.reservation.v1");
}
