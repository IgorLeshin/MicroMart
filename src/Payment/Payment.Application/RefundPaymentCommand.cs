namespace Payment.Application;

// From a consumed refund-payment (docs/api/events/schemas/refund-payment.v1.json).
// data.reason is not needed: a Succeeded payment is refunded whatever the
// reason was (docs/07).
public sealed record RefundPaymentCommand(Guid EventId, Guid OrderId);
