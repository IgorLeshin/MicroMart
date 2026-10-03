using Payment.Domain;

namespace Payment.Application;

// From a consumed charge-payment (docs/api/events/schemas/charge-payment.v1.json).
// EventId is the dedupe key (NFR-ARC-04) and the causationId of the event
// this produces.
public sealed record ChargePaymentCommand(Guid EventId, Guid OrderId, Money Amount);
