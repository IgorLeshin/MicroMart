using Microsoft.Extensions.Logging;
using Order.Application;

namespace Order.Infrastructure;

// What the saga did with a participant's reply, for both reply handlers.
// Ignored replies are normal (docs/07 races) - Information, with the saga
// state that made them late; an unknown order is a Warning.
internal static partial class SagaReplyLog
{
    public static void Outcome(ILogger logger, string eventType, Guid orderId, TransitionResult result)
    {
        switch (result.Status)
        {
            case TransitionStatus.NotAllowed:
                Ignored(logger, eventType, orderId, result.Saga?.State);
                break;
            case TransitionStatus.NotFound:
                UnknownOrder(logger, eventType, orderId);
                break;
            case TransitionStatus.Applied:
            case TransitionStatus.AlreadyInState:
            case TransitionStatus.Duplicate:
            default:
                break;
        }
    }

    // SagaState is null for an order without a saga (docs/07 "Transition from choreography").
    [LoggerMessage(Level = LogLevel.Information, Message = "{EventType} for order {OrderId} ignored: saga is {SagaState} (docs/07 races).")]
    private static partial void Ignored(ILogger logger, string eventType, Guid orderId, Order.Domain.SagaState? sagaState);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{EventType} refers to unknown order {OrderId}; ignored.")]
    private static partial void UnknownOrder(ILogger logger, string eventType, Guid orderId);
}
