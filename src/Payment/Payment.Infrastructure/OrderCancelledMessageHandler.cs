using BuildingBlocks.Messaging;
using Microsoft.Extensions.Logging;
using Payment.Application;

namespace Payment.Infrastructure;

// FR-PAY-02 compensation: order.cancelled -> refund a Succeeded payment
// (docs/07). Public: unit-tested directly.
public sealed partial class OrderCancelledMessageHandler(
    RefundPaymentHandler handler,
    ILogger<OrderCancelledMessageHandler> logger) : IMessageHandler
{
    public const string EventType = "order.cancelled";

    public async Task HandleAsync(ConsumedEvent message, CancellationToken cancellationToken)
    {
        var command = OrderCancelledEventParser.Parse(message.Payload);
        var outcome = await handler.HandleAsync(command, cancellationToken);

        if (outcome == RefundPaymentOutcome.Refunded)
        {
            LogRefunded(command.OrderId);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Payment for cancelled order {OrderId} refunded.")]
    private partial void LogRefunded(Guid orderId);
}
