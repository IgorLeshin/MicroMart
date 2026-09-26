using Order.Domain;

namespace Order.Application;

public interface IOrderRepository
{
    // Persists the order and its outbox row in one transaction (NFR-ARC-03) -
    // this port only promises atomicity between "the order exists" and "the
    // event to publish it is durably queued"; it does not know or construct
    // event envelopes itself, that is the caller's job (a future
    // create-order handler). outboxMessageId is the caller's choice, not
    // generated here, so it can match the eventId inside outboxMessagePayload
    // for correlation.
    Task AddAsync(
        CustomerOrder order,
        Guid outboxMessageId,
        string outboxMessageType,
        string outboxMessagePayload,
        DateTimeOffset now,
        CancellationToken cancellationToken);
}
