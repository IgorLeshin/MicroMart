namespace Payment.Application;

// From a consumed order.cancelled (docs/api/events/schemas/order.cancelled.v1.json).
// data.reason is not needed: a Succeeded payment is refunded whatever the
// reason was (docs/07).
public sealed record RefundPaymentCommand(Guid EventId, Guid OrderId);
