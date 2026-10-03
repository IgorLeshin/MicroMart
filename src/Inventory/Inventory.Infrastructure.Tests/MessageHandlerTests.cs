using BuildingBlocks.Messaging;
using Inventory.Application;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Inventory.Infrastructure.Tests;

// The seam between BuildingBlocks.Messaging and Inventory: a delivered event
// reaches the reservation logic under the eventId of that same event (the
// dedupe key, NFR-ARC-04). What the logic then does is covered by
// Inventory.Application.Tests and ReservationRepositoryTests.
public sealed class MessageHandlerTests
{
    private readonly IReservationTransaction _transaction = Substitute.For<IReservationTransaction>();
    private readonly IReservationRepository _repository = Substitute.For<IReservationRepository>();

    public MessageHandlerTests()
    {
        _repository.BeginAsync(default).ReturnsForAnyArgs(_transaction);
        _transaction.IsProcessedAsync(default, default).ReturnsForAnyArgs(true);
    }

    [Fact]
    public async Task ReserveStock_IsCheckedForDuplicatesUnderItsEventId()
    {
        var handler = new ReserveStockMessageHandler(
            new ReserveStockHandler(_repository, TimeProvider.System), NullLogger<ReserveStockMessageHandler>.Instance);

        await handler.HandleAsync(Message(ReserveStockMessageHandler.EventType, ReserveStockCommandParserTests.Payload), CancellationToken.None);

        await _transaction.Received(1).IsProcessedAsync(Guid.Parse("0192f0c8-0000-7000-8000-000000000001"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReleaseReservation_IsCheckedForDuplicatesUnderItsEventId()
    {
        var handler = new ReleaseReservationMessageHandler(
            new ReleaseReservationHandler(_repository, TimeProvider.System), NullLogger<ReleaseReservationMessageHandler>.Instance);

        await handler.HandleAsync(Message(ReleaseReservationMessageHandler.EventType, ReleaseReservationCommandParserTests.Payload), CancellationToken.None);

        await _transaction.Received(1).IsProcessedAsync(Guid.Parse("0192f0c8-0000-7000-8000-000000000011"), Arg.Any<CancellationToken>());
    }

    private static ConsumedEvent Message(string eventType, string payload) =>
        new(Guid.CreateVersion7(), eventType, "inventory.commands.v1", "0192f0c8-0000-7000-8000-000000000002", payload);
}
