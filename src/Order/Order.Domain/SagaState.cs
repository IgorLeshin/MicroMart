namespace Order.Domain;

// order.openapi.yaml SagaState, docs/07 "Orchestration" state machine.
// Final: Completed, Rejected, Compensated. Paid is not final - the customer
// may still cancel, which refunds (FR-ORD-06).
public enum SagaState
{
    // reserve-stock sent, waiting for reservation.created / rejected.
    Reserving,

    // charge-payment sent, waiting for payment.succeeded / failed.
    Charging,

    Paid,
    Completed,

    // Stock was short; nothing was reserved, nothing to compensate.
    Rejected,

    // Compensation commands sent, waiting for their confirmations.
    Compensating,

    Compensated,
}
