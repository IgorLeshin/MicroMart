using Order.Domain;

namespace Order.Domain.Tests;

// docs/07 "Order: state machine": every transition answers Applied,
// AlreadyInState (a repeat - HTTP 200, event ignored) or NotAllowed (HTTP
// 409, event ignored), and never throws for a status mismatch.
public class OrderTransitionTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);

    private static CustomerOrder NewOrder() =>
        CustomerOrder.Create(Guid.CreateVersion7(), [new OrderItem(Guid.CreateVersion7(), "Widget", 1, Money.Create(10m, "EUR"))], Now);

    private static CustomerOrder OrderIn(OrderStatus status)
    {
        var order = NewOrder();
        switch (status)
        {
            case OrderStatus.Confirmed:
                order.Confirm();
                break;
            case OrderStatus.Paid:
                order.Confirm();
                order.MarkPaid();
                break;
            case OrderStatus.Completed:
                order.Confirm();
                order.MarkPaid();
                order.Complete();
                break;
            case OrderStatus.Cancelled:
                order.Cancel(CancellationReason.CustomerRequest);
                break;
            case OrderStatus.Created:
            default:
                break;
        }

        order.Status.ShouldBe(status);
        return order;
    }

    [Fact]
    public void Confirm_FromCreated_MovesToConfirmed()
    {
        var order = NewOrder();

        order.Confirm().ShouldBe(TransitionOutcome.Applied);
        order.Status.ShouldBe(OrderStatus.Confirmed);
    }

    [Theory]
    [InlineData(OrderStatus.Confirmed, TransitionOutcome.AlreadyInState)]
    [InlineData(OrderStatus.Paid, TransitionOutcome.NotAllowed)]
    [InlineData(OrderStatus.Cancelled, TransitionOutcome.NotAllowed)]
    public void Confirm_FromAnyOtherStatus_ChangesNothing(OrderStatus from, TransitionOutcome expected)
    {
        var order = OrderIn(from);

        order.Confirm().ShouldBe(expected);
        order.Status.ShouldBe(from);
    }

    [Fact]
    public void MarkPaid_FromConfirmed_MovesToPaid()
    {
        var order = OrderIn(OrderStatus.Confirmed);

        order.MarkPaid().ShouldBe(TransitionOutcome.Applied);
        order.Status.ShouldBe(OrderStatus.Paid);
    }

    // docs/07 races: payment.succeeded after a timeout cancellation is ignored.
    [Theory]
    [InlineData(OrderStatus.Created)]
    [InlineData(OrderStatus.Cancelled)]
    public void MarkPaid_OutsideConfirmed_IsNotAllowed(OrderStatus from)
    {
        var order = OrderIn(from);

        order.MarkPaid().ShouldBe(TransitionOutcome.NotAllowed);
        order.Status.ShouldBe(from);
    }

    [Fact]
    public void Complete_FromPaid_MovesToCompleted()
    {
        var order = OrderIn(OrderStatus.Paid);

        order.Complete().ShouldBe(TransitionOutcome.Applied);
        order.Status.ShouldBe(OrderStatus.Completed);
    }

    [Theory]
    [InlineData(OrderStatus.Completed, TransitionOutcome.AlreadyInState)]
    [InlineData(OrderStatus.Created, TransitionOutcome.NotAllowed)]
    [InlineData(OrderStatus.Confirmed, TransitionOutcome.NotAllowed)]
    [InlineData(OrderStatus.Cancelled, TransitionOutcome.NotAllowed)]
    public void Complete_FromAnyOtherStatus_ChangesNothing(OrderStatus from, TransitionOutcome expected)
    {
        var order = OrderIn(from);

        order.Complete().ShouldBe(expected);
        order.Status.ShouldBe(from);
    }

    // Which statuses each reason may cancel from (docs/07 state machine table).
    [Theory]
    [InlineData(CancellationReason.OutOfStock, OrderStatus.Created)]
    [InlineData(CancellationReason.PaymentFailed, OrderStatus.Confirmed)]
    [InlineData(CancellationReason.Timeout, OrderStatus.Created)]
    [InlineData(CancellationReason.Timeout, OrderStatus.Confirmed)]
    [InlineData(CancellationReason.CustomerRequest, OrderStatus.Created)]
    [InlineData(CancellationReason.CustomerRequest, OrderStatus.Confirmed)]
    [InlineData(CancellationReason.CustomerRequest, OrderStatus.Paid)]
    public void Cancel_FromAnAllowedStatus_CancelsWithTheReason(CancellationReason reason, OrderStatus from)
    {
        var order = OrderIn(from);

        order.Cancel(reason).ShouldBe(TransitionOutcome.Applied);
        order.Status.ShouldBe(OrderStatus.Cancelled);
        order.CancellationReason.ShouldBe(reason);
    }

    [Theory]
    [InlineData(CancellationReason.OutOfStock, OrderStatus.Confirmed)]
    [InlineData(CancellationReason.PaymentFailed, OrderStatus.Created)]
    [InlineData(CancellationReason.PaymentFailed, OrderStatus.Paid)]
    [InlineData(CancellationReason.Timeout, OrderStatus.Paid)]
    [InlineData(CancellationReason.CustomerRequest, OrderStatus.Completed)]
    [InlineData(CancellationReason.Timeout, OrderStatus.Completed)]
    public void Cancel_FromADisallowedStatus_IsNotAllowed(CancellationReason reason, OrderStatus from)
    {
        var order = OrderIn(from);

        order.Cancel(reason).ShouldBe(TransitionOutcome.NotAllowed);
        order.Status.ShouldBe(from);
        order.CancellationReason.ShouldBeNull();
    }

    // FR-ORD-06: cancelling an already cancelled order is not an error and
    // keeps the first reason (no second compensation).
    [Fact]
    public void Cancel_AnAlreadyCancelledOrder_KeepsTheFirstReason()
    {
        var order = OrderIn(OrderStatus.Created);
        order.Cancel(CancellationReason.Timeout);

        order.Cancel(CancellationReason.CustomerRequest).ShouldBe(TransitionOutcome.AlreadyInState);
        order.CancellationReason.ShouldBe(CancellationReason.Timeout);
    }

    [Fact]
    public void NewOrder_HasNoCancellationReason() => NewOrder().CancellationReason.ShouldBeNull();
}
