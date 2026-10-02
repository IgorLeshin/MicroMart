using BuildingBlocks.Messaging;
using Inventory.Application;
using Microsoft.Extensions.Logging;

namespace Inventory.Infrastructure;

// FR-INV-02 compensation: order.cancelled -> release the order's reservation
// if Inventory holds one (docs/07). Public: unit-tested directly.
public sealed partial class OrderCancelledMessageHandler(
    ReleaseReservationHandler handler,
    ILogger<OrderCancelledMessageHandler> logger) : IMessageHandler
{
    public const string EventType = "order.cancelled";

    public async Task HandleAsync(ConsumedEvent message, CancellationToken cancellationToken)
    {
        var command = OrderCancelledEventParser.Parse(message.Payload);
        var outcome = await handler.HandleAsync(command, cancellationToken);

        if (outcome == ReleaseReservationOutcome.Released)
        {
            LogReleased(command.OrderId);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Reservation for cancelled order {OrderId} released.")]
    private partial void LogReleased(Guid orderId);
}
