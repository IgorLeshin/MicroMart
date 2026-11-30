using Order.Domain;

namespace Order.Domain.Tests;

// docs/07 "Orchestration", saga state machine table: every step either moves
// the saga and names the commands to send, or is Ignored (a reply in the
// wrong state - logged, never an exception).
public class OrderSagaTests
{
    private static readonly DateTimeOffset Start = new(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Later = Start.AddMinutes(1);

    private static OrderSaga SagaIn(SagaState state)
    {
        var (saga, _) = OrderSaga.Start(Guid.CreateVersion7(), Start);
        switch (state)
        {
            case SagaState.Charging:
                saga.OnReserved(Start);
                break;
            case SagaState.Paid:
                saga.OnReserved(Start);
                saga.OnPaymentSucceeded(Start);
                break;
            case SagaState.Completed:
                saga.OnReserved(Start);
                saga.OnPaymentSucceeded(Start);
                saga.Complete(Start);
                break;
            case SagaState.Rejected:
                saga.OnReservationRejected(Start);
                break;
            case SagaState.Compensating:
                saga.OnReserved(Start);
                saga.Cancel(Start);
                break;
            case SagaState.Compensated:
                saga.Cancel(Start);
                saga.OnReservationReleased(Start);
                break;
            case SagaState.Reserving:
            default:
                break;
        }

        saga.State.ShouldBe(state);
        return saga;
    }

    [Fact]
    public void Start_IsReservingAndAsksToReserveStock()
    {
        var orderId = Guid.CreateVersion7();

        var (saga, commands) = OrderSaga.Start(orderId, Start);

        saga.OrderId.ShouldBe(orderId);
        saga.State.ShouldBe(SagaState.Reserving);
        saga.CreatedAt.ShouldBe(Start);
        saga.UpdatedAt.ShouldBe(Start);
        saga.ReleasePending.ShouldBeFalse();
        saga.RefundPending.ShouldBeFalse();
        commands.ShouldBe([SagaCommand.ReserveStock]);
    }

    [Fact]
    public void Reserved_MovesToChargingAndAsksToCharge()
    {
        var saga = SagaIn(SagaState.Reserving);

        var step = saga.OnReserved(Later);

        step.Applied.ShouldBeTrue();
        step.Commands.ShouldBe([SagaCommand.ChargePayment]);
        saga.State.ShouldBe(SagaState.Charging);
        saga.UpdatedAt.ShouldBe(Later);
    }

    [Fact]
    public void Rejected_EndsWithNothingToCompensate()
    {
        var saga = SagaIn(SagaState.Reserving);

        var step = saga.OnReservationRejected(Later);

        step.Applied.ShouldBeTrue();
        step.Commands.ShouldBeEmpty();
        saga.State.ShouldBe(SagaState.Rejected);
    }

    [Fact]
    public void PaymentSucceeded_MovesToPaid()
    {
        var saga = SagaIn(SagaState.Charging);

        var step = saga.OnPaymentSucceeded(Later);

        step.Applied.ShouldBeTrue();
        step.Commands.ShouldBeEmpty();
        saga.State.ShouldBe(SagaState.Paid);
    }

    // Nothing was charged on payment.failed (docs/07, fake provider), so
    // only the reservation is compensated.
    [Fact]
    public void PaymentFailed_CompensatesOnlyTheReservation()
    {
        var saga = SagaIn(SagaState.Charging);

        var step = saga.OnPaymentFailed(Later);

        step.Commands.ShouldBe([SagaCommand.ReleaseReservation]);
        saga.State.ShouldBe(SagaState.Compensating);
        saga.ReleasePending.ShouldBeTrue();
        saga.RefundPending.ShouldBeFalse();
    }

    [Fact]
    public void CancelWhileReserving_ReleasesOnly()
    {
        var saga = SagaIn(SagaState.Reserving);

        var step = saga.Cancel(Later);

        step.Commands.ShouldBe([SagaCommand.ReleaseReservation]);
        saga.State.ShouldBe(SagaState.Compensating);
        saga.ReleasePending.ShouldBeTrue();
        saga.RefundPending.ShouldBeFalse();
    }

    // Charging: the charge may still be in flight - refund-payment goes to
    // the same topic after charge-payment and answers NothingToRefund if
    // the charge did not go through (docs/07 races).
    [Theory]
    [InlineData(SagaState.Charging)]
    [InlineData(SagaState.Paid)]
    public void CancelAfterReservation_ReleasesAndRefunds(SagaState state)
    {
        var saga = SagaIn(state);

        var step = saga.Cancel(Later);

        step.Commands.ShouldBe([SagaCommand.ReleaseReservation, SagaCommand.RefundPayment]);
        saga.State.ShouldBe(SagaState.Compensating);
        saga.ReleasePending.ShouldBeTrue();
        saga.RefundPending.ShouldBeTrue();
    }

    [Fact]
    public void Complete_FromPaid_IsFinal()
    {
        var saga = SagaIn(SagaState.Paid);

        var step = saga.Complete(Later);

        step.Applied.ShouldBeTrue();
        step.Commands.ShouldBeEmpty();
        saga.State.ShouldBe(SagaState.Completed);
    }

    [Fact]
    public void Compensating_EndsOnlyWhenEveryCompensationIsConfirmed()
    {
        var saga = SagaIn(SagaState.Compensating);

        saga.OnPaymentRefunded(Later).Applied.ShouldBeTrue();
        saga.State.ShouldBe(SagaState.Compensating);
        saga.RefundPending.ShouldBeFalse();

        saga.OnReservationReleased(Later).Applied.ShouldBeTrue();
        saga.State.ShouldBe(SagaState.Compensated);
        saga.ReleasePending.ShouldBeFalse();
        saga.UpdatedAt.ShouldBe(Later);
    }

    // Security review, step 11: the refund answered NothingToRefund, then the
    // charge it overlapped with succeeded (two payment-api pods in a rolling
    // update) - the money must go back.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASuccessAfterTheRefundWasAnswered_RefundsAgain(bool releaseAlsoConfirmed)
    {
        var saga = SagaIn(SagaState.Compensating);
        saga.OnPaymentRefunded(Start);
        if (releaseAlsoConfirmed)
        {
            saga.OnReservationReleased(Start);
            saga.State.ShouldBe(SagaState.Compensated);
        }

        var step = saga.OnPaymentSucceeded(Later);

        step.Commands.ShouldBe([SagaCommand.RefundPayment]);
        saga.State.ShouldBe(SagaState.Compensating);
        saga.RefundPending.ShouldBeTrue();
        saga.ReleasePending.ShouldBe(!releaseAlsoConfirmed);
    }

    [Fact]
    public void AConfirmationThatWasNotAwaited_IsIgnored()
    {
        var saga = SagaIn(SagaState.Reserving);
        saga.Cancel(Start);

        var step = saga.OnPaymentRefunded(Later);

        step.ShouldBe(SagaStep.Ignored);
        saga.State.ShouldBe(SagaState.Compensating);
        saga.UpdatedAt.ShouldBe(Start);
    }

    // docs/07 races: a reply to the forward command that arrives after a
    // cancellation is ignored - the compensation behind it settles it.
    public static TheoryData<SagaState, string> IgnoredSteps => new()
    {
        { SagaState.Compensating, nameof(OrderSaga.OnReserved) },
        { SagaState.Compensating, nameof(OrderSaga.OnReservationRejected) },
        { SagaState.Compensating, nameof(OrderSaga.OnPaymentSucceeded) },
        { SagaState.Compensating, nameof(OrderSaga.OnPaymentFailed) },
        { SagaState.Compensating, nameof(OrderSaga.Cancel) },
        { SagaState.Charging, nameof(OrderSaga.OnReserved) },
        { SagaState.Reserving, nameof(OrderSaga.OnPaymentSucceeded) },
        { SagaState.Reserving, nameof(OrderSaga.Complete) },
        { SagaState.Paid, nameof(OrderSaga.OnPaymentFailed) },
        { SagaState.Completed, nameof(OrderSaga.Cancel) },
        { SagaState.Rejected, nameof(OrderSaga.Cancel) },
        { SagaState.Compensated, nameof(OrderSaga.OnReservationReleased) },
        { SagaState.Paid, nameof(OrderSaga.OnReservationReleased) },
    };

    [Theory]
    [MemberData(nameof(IgnoredSteps))]
    public void AStepInTheWrongState_IsIgnoredAndChangesNothing(SagaState state, string step)
    {
        var saga = SagaIn(state);

        var result = step switch
        {
            nameof(OrderSaga.OnReserved) => saga.OnReserved(Later),
            nameof(OrderSaga.OnReservationRejected) => saga.OnReservationRejected(Later),
            nameof(OrderSaga.OnPaymentSucceeded) => saga.OnPaymentSucceeded(Later),
            nameof(OrderSaga.OnPaymentFailed) => saga.OnPaymentFailed(Later),
            nameof(OrderSaga.Cancel) => saga.Cancel(Later),
            nameof(OrderSaga.Complete) => saga.Complete(Later),
            nameof(OrderSaga.OnReservationReleased) => saga.OnReservationReleased(Later),
            _ => throw new ArgumentOutOfRangeException(nameof(step), step, null),
        };

        result.ShouldBe(SagaStep.Ignored);
        saga.State.ShouldBe(state);
        saga.UpdatedAt.ShouldBe(Start);
    }
}
