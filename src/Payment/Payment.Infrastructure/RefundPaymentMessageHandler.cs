using BuildingBlocks.Messaging;
using Microsoft.Extensions.Logging;
using Payment.Application;

namespace Payment.Infrastructure;

// FR-PAY-02 compensation: refund-payment -> refund a Succeeded payment
// (docs/07). Public: unit-tested directly.
public sealed partial class RefundPaymentMessageHandler(
    RefundPaymentHandler handler,
    ILogger<RefundPaymentMessageHandler> logger) : IMessageHandler
{
    public const string EventType = "refund-payment";

    public async Task HandleAsync(ConsumedEvent message, CancellationToken cancellationToken)
    {
        var command = RefundPaymentCommandParser.Parse(message.Payload);
        var outcome = await handler.HandleAsync(command, cancellationToken);

        if (outcome == RefundPaymentOutcome.Refunded)
        {
            LogRefunded(command.OrderId);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Payment for order {OrderId} refunded on refund-payment; payment.refunded queued.")]
    private partial void LogRefunded(Guid orderId);
}
