using Inventory.Domain;

namespace Inventory.Domain.Tests;

public class ReservationTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid OrderId = Guid.CreateVersion7();

    private static Dictionary<Guid, Stock> Stocks(params Stock[] stocks) => stocks.ToDictionary(s => s.ProductId);

    [Fact]
    public void TryReserve_WithEnoughStockForEveryItem_ReservesAllAndDecreasesStock()
    {
        var a = Stock.Create(Guid.CreateVersion7(), 10, Now);
        var b = Stock.Create(Guid.CreateVersion7(), 1, Now);
        var later = Now.AddMinutes(1);

        var attempt = Reservation.TryReserve(OrderId, [new(a.ProductId, 3), new(b.ProductId, 1)], Stocks(a, b), later);

        attempt.Reservation.ShouldNotBeNull();
        attempt.Shortages.ShouldBeEmpty();
        attempt.Reservation.OrderId.ShouldBe(OrderId);
        attempt.Reservation.Status.ShouldBe(ReservationStatus.Reserved);
        attempt.Reservation.Items.ShouldBe([new ReservationItem(a.ProductId, 3), new ReservationItem(b.ProductId, 1)], ignoreOrder: true);
        attempt.Reservation.CreatedAt.ShouldBe(later);
        a.Quantity.ShouldBe(7);
        b.Quantity.ShouldBe(0);
    }

    // FR-INV-03 "all or nothing": one short item means no Stock changes at all,
    // and every short item is reported, not just the first one found.
    [Fact]
    public void TryReserve_WithAnyShortItem_ReservesNothingAndReportsEveryShortage()
    {
        var enough = Stock.Create(Guid.CreateVersion7(), 10, Now);
        var shortA = Stock.Create(Guid.CreateVersion7(), 1, Now);
        var shortB = Stock.Create(Guid.CreateVersion7(), 0, Now);

        var attempt = Reservation.TryReserve(
            OrderId,
            [new(enough.ProductId, 2), new(shortA.ProductId, 2), new(shortB.ProductId, 1)],
            Stocks(enough, shortA, shortB),
            Now);

        attempt.Reservation.ShouldBeNull();
        attempt.Shortages.ShouldBe(
            [new StockShortage(shortA.ProductId, 2, 1), new StockShortage(shortB.ProductId, 1, 0)], ignoreOrder: true);
        enough.Quantity.ShouldBe(10);
        shortA.Quantity.ShouldBe(1);
    }

    // docs/07: a product with no stock record has available = 0 (ADR-0013 -
    // Inventory still does not validate productId against Catalog).
    [Fact]
    public void TryReserve_WithAProductThatHasNoStockRecord_ReportsItAsShortOfZero()
    {
        var unknownProductId = Guid.CreateVersion7();

        var attempt = Reservation.TryReserve(OrderId, [new(unknownProductId, 2)], Stocks(), Now);

        attempt.Reservation.ShouldBeNull();
        attempt.Shortages.ShouldBe([new StockShortage(unknownProductId, 2, 0)]);
    }

    // Two lines for the same product are one demand - checking them one by
    // one against the same available amount would over-reserve.
    [Fact]
    public void TryReserve_WithTheSameProductTwice_ChecksAndReservesTheSum()
    {
        var stock = Stock.Create(Guid.CreateVersion7(), 3, Now);

        var attempt = Reservation.TryReserve(OrderId, [new(stock.ProductId, 2), new(stock.ProductId, 2)], Stocks(stock), Now);

        attempt.Reservation.ShouldBeNull();
        attempt.Shortages.ShouldBe([new StockShortage(stock.ProductId, 4, 3)]);
        stock.Quantity.ShouldBe(3);
    }

    [Fact]
    public void TryReserve_WithNoItems_Throws()
    {
        Should.Throw<ArgumentException>(() => Reservation.TryReserve(OrderId, [], Stocks(), Now));
    }

    [Fact]
    public void TryReserve_WithEmptyOrderId_Throws()
    {
        var stock = Stock.Create(Guid.CreateVersion7(), 3, Now);

        Should.Throw<ArgumentException>(() => Reservation.TryReserve(Guid.Empty, [new(stock.ProductId, 1)], Stocks(stock), Now));
    }

    [Fact]
    public void Release_OfAHeldReservation_ReturnsEveryItemToStock()
    {
        var a = Stock.Create(Guid.CreateVersion7(), 5, Now);
        var b = Stock.Create(Guid.CreateVersion7(), 5, Now);
        var reservation = Reservation.TryReserve(OrderId, [new(a.ProductId, 2), new(b.ProductId, 5)], Stocks(a, b), Now).Reservation!;
        var later = Now.AddMinutes(5);

        var released = reservation.Release(Stocks(a, b), later);

        released.ShouldBeTrue();
        reservation.Status.ShouldBe(ReservationStatus.Released);
        reservation.UpdatedAt.ShouldBe(later);
        a.Quantity.ShouldBe(5);
        b.Quantity.ShouldBe(5);
    }

    // Compensation runs at least once (docs/07): a second release must not
    // put the units back twice.
    [Fact]
    public void Release_OfAnAlreadyReleasedReservation_IsANoOp()
    {
        var stock = Stock.Create(Guid.CreateVersion7(), 5, Now);
        var reservation = Reservation.TryReserve(OrderId, [new(stock.ProductId, 2)], Stocks(stock), Now).Reservation!;
        reservation.Release(Stocks(stock), Now);

        var released = reservation.Release(Stocks(stock), Now.AddMinutes(1));

        released.ShouldBeFalse();
        stock.Quantity.ShouldBe(5);
    }

    [Fact]
    public void Release_WithoutTheStockOfAReservedItem_Throws()
    {
        var stock = Stock.Create(Guid.CreateVersion7(), 5, Now);
        var reservation = Reservation.TryReserve(OrderId, [new(stock.ProductId, 2)], Stocks(stock), Now).Reservation!;

        Should.Throw<InvalidOperationException>(() => reservation.Release(Stocks(), Now));
        reservation.Status.ShouldBe(ReservationStatus.Reserved);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void ReservationItem_WithNonPositiveQuantity_Throws(int quantity)
    {
        Should.Throw<ArgumentOutOfRangeException>(() => new ReservationItem(Guid.CreateVersion7(), quantity));
    }
}
