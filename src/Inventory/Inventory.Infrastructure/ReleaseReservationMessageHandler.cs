using BuildingBlocks.Messaging;
using Inventory.Application;
using Microsoft.Extensions.Logging;

namespace Inventory.Infrastructure;

// FR-INV-02 compensation: release-reservation -> release the order's reservation
// if Inventory holds one (docs/07). Public: unit-tested directly.
public sealed partial class ReleaseReservationMessageHandler(
    ReleaseReservationHandler handler,
    ILogger<ReleaseReservationMessageHandler> logger) : IMessageHandler
{
    public const string EventType = "release-reservation";

    public async Task HandleAsync(ConsumedEvent message, CancellationToken cancellationToken)
    {
        var command = ReleaseReservationCommandParser.Parse(message.Payload);
        var outcome = await handler.HandleAsync(command, cancellationToken);

        if (outcome == ReleaseReservationOutcome.Released)
        {
            LogReleased(command.OrderId);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Reservation for order {OrderId} released on release-reservation; reservation.released queued.")]
    private partial void LogReleased(Guid orderId);
}
