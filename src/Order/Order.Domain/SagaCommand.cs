namespace Order.Domain;

// What the saga asks a participant to do (docs/07 "Commands and replies").
// The domain only names the command; Application builds the message and
// queues it in the same transaction as the saga step (ADR-0022).
public enum SagaCommand
{
    ReserveStock,
    ChargePayment,
    ReleaseReservation,
    RefundPayment,
}
