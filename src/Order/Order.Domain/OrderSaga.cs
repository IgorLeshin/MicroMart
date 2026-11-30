namespace Order.Domain;

// The orchestrator's record of one order's saga (docs/07 "Orchestration",
// ADR-0022). Separate from CustomerOrder: the order answers "what did the
// customer get", the saga answers "what is the process waiting for".
// Application changes both in one transaction. Knows nothing about Kafka:
// a step returns the commands to send.
public sealed class OrderSaga
{
    public Guid OrderId { get; }
    public SagaState State { get; private set; }

    // A compensation command was sent and its confirmation has not arrived.
    public bool ReleasePending { get; private set; }
    public bool RefundPending { get; private set; }

    // The saga deadline (FR-ORD-07) counts from CreatedAt; a stuck
    // compensation is measured from UpdatedAt (docs/07 timeouts).
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private OrderSaga(Guid orderId, DateTimeOffset now)
    {
        OrderId = orderId;
        State = SagaState.Reserving;
        CreatedAt = now;
        UpdatedAt = now;
    }

    // Used only by EF Core to materialize rows.
    private OrderSaga()
    {
    }

    public static (OrderSaga Saga, IReadOnlyList<SagaCommand> Commands) Start(Guid orderId, DateTimeOffset now)
    {
        if (orderId == Guid.Empty)
        {
            throw new ArgumentException("Saga must belong to an order.", nameof(orderId));
        }

        return (new OrderSaga(orderId, now), [SagaCommand.ReserveStock]);
    }

    // reservation.created.
    public SagaStep OnReserved(DateTimeOffset now) =>
        Move(SagaState.Reserving, SagaState.Charging, now, SagaCommand.ChargePayment);

    // reservation.rejected: all or nothing, so nothing is held.
    public SagaStep OnReservationRejected(DateTimeOffset now) =>
        Move(SagaState.Reserving, SagaState.Rejected, now);

    // payment.succeeded. Normally Charging -> Paid. After a cancellation it
    // is ignored while refund-payment is still pending: that refund sits
    // behind the charge in payments.commands.v1 and returns the money. With
    // no refund pending any more (it already answered NothingToRefund) a
    // success means the charge and the refund overlapped - possible only
    // while two payment-api pods run during a rolling update - and money was
    // taken for a cancelled order: refund again (security review, step 11).
    public SagaStep OnPaymentSucceeded(DateTimeOffset now) => State switch
    {
        SagaState.Charging => Move(SagaState.Charging, SagaState.Paid, now),
        SagaState.Compensating or SagaState.Compensated when !RefundPending => RefundAgain(now),
        _ => SagaStep.Ignored,
    };

    // payment.failed: nothing was charged, only the reservation is undone.
    public SagaStep OnPaymentFailed(DateTimeOffset now) =>
        State == SagaState.Charging ? Compensate(now, refund: false) : SagaStep.Ignored;

    // Customer cancellation (FR-ORD-06) or the saga deadline (FR-ORD-07).
    // In Charging the charge may still be in flight, so it is refunded too;
    // Payment answers NothingToRefund if it did not go through.
    public SagaStep Cancel(DateTimeOffset now) => State switch
    {
        SagaState.Reserving => Compensate(now, refund: false),
        SagaState.Charging or SagaState.Paid => Compensate(now, refund: true),
        _ => SagaStep.Ignored,
    };

    // FR-ORD-05.
    public SagaStep Complete(DateTimeOffset now) =>
        Move(SagaState.Paid, SagaState.Completed, now);

    // reservation.released (Released or NothingToRelease - both settle it).
    public SagaStep OnReservationReleased(DateTimeOffset now)
    {
        if (State != SagaState.Compensating || !ReleasePending)
        {
            return SagaStep.Ignored;
        }

        ReleasePending = false;
        return Settle(now);
    }

    // payment.refunded (Refunded or NothingToRefund).
    public SagaStep OnPaymentRefunded(DateTimeOffset now)
    {
        if (State != SagaState.Compensating || !RefundPending)
        {
            return SagaStep.Ignored;
        }

        RefundPending = false;
        return Settle(now);
    }

    private SagaStep Move(SagaState from, SagaState to, DateTimeOffset now, params SagaCommand[] commands)
    {
        if (State != from)
        {
            return SagaStep.Ignored;
        }

        State = to;
        UpdatedAt = now;
        return SagaStep.Moved(commands);
    }

    private SagaStep Compensate(DateTimeOffset now, bool refund)
    {
        State = SagaState.Compensating;
        ReleasePending = true;
        RefundPending = refund;
        UpdatedAt = now;
        return refund
            ? SagaStep.Moved(SagaCommand.ReleaseReservation, SagaCommand.RefundPayment)
            : SagaStep.Moved(SagaCommand.ReleaseReservation);
    }

    private SagaStep RefundAgain(DateTimeOffset now)
    {
        State = SagaState.Compensating;
        RefundPending = true;
        UpdatedAt = now;
        return SagaStep.Moved(SagaCommand.RefundPayment);
    }

    private SagaStep Settle(DateTimeOffset now)
    {
        if (!ReleasePending && !RefundPending)
        {
            State = SagaState.Compensated;
        }

        UpdatedAt = now;
        return SagaStep.Moved();
    }
}
