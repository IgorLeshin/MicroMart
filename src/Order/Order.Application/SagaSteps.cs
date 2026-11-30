using Order.Domain;

namespace Order.Application;

// Pairs a CustomerOrder transition with an OrderSaga step (docs/07
// "Orchestration"). Both always move together in one transaction, so a
// disagreement between them is a bug, not a race - it throws, and the
// message is retried and dead-lettered instead of being half-applied.
internal static class SagaSteps
{
    // A participant's reply: the saga decides whether it fits the current
    // state (a late reply is ignored, docs/07 races); the order follows.
    public static StepResult OnReply(
        CustomerOrder order,
        OrderSaga? saga,
        Func<OrderSaga, SagaStep> sagaStep,
        Func<CustomerOrder, TransitionOutcome>? orderStep = null)
    {
        if (saga is null)
        {
            return StepResult.Of(TransitionOutcome.NotAllowed);
        }

        var step = sagaStep(saga);
        if (!step.Applied)
        {
            return StepResult.Of(TransitionOutcome.NotAllowed);
        }

        if (orderStep is not null && orderStep(order) != TransitionOutcome.Applied)
        {
            throw Disagreement(order, saga);
        }

        return new StepResult(TransitionOutcome.Applied, step.Commands);
    }

    // HTTP cancel/complete or the deadline: the order's rules decide (they
    // define 200 vs 409, docs/07); the saga follows with its commands.
    public static StepResult OnOrder(
        CustomerOrder order,
        OrderSaga? saga,
        Func<CustomerOrder, TransitionOutcome> orderStep,
        Func<OrderSaga, SagaStep> sagaStep)
    {
        var outcome = orderStep(order);
        if (outcome != TransitionOutcome.Applied)
        {
            return StepResult.Of(outcome);
        }

        if (saga is null)
        {
            throw Disagreement(order, saga);
        }

        var step = sagaStep(saga);
        if (!step.Applied)
        {
            throw Disagreement(order, saga);
        }

        return new StepResult(TransitionOutcome.Applied, step.Commands);
    }

    private static InvalidOperationException Disagreement(CustomerOrder order, OrderSaga? saga) =>
        new($"Order {order.Id} is {order.Status} but its saga is {saga?.State.ToString() ?? "missing"}.");
}
