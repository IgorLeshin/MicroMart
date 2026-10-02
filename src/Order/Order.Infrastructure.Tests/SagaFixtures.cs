namespace Order.Infrastructure.Tests;

// Consumed-event fixtures, shaped like docs/api/events/schemas/reservation.*.v1.json
// and payment.*.v1.json;
// EventContractTests proves each one is contract-valid.
internal static class SagaFixtures
{
    public const string ReservationCreated = """
        {
          "eventId": "0192f0c8-0000-7000-8000-000000000021",
          "eventType": "reservation.created",
          "eventVersion": 1,
          "occurredAt": "2026-10-02T10:15:00Z",
          "producer": "inventory-service",
          "correlationId": "0192f0c8-0000-7000-8000-000000000002",
          "causationId": "0192f0c8-0000-7000-8000-000000000001",
          "data": {
            "orderId": "0192f0c8-0000-7000-8000-000000000002",
            "items": [ { "productId": "0192f0c8-0000-7000-8000-000000000004", "quantity": 2 } ]
          }
        }
        """;

    public const string ReservationRejected = """
        {
          "eventId": "0192f0c8-0000-7000-8000-000000000022",
          "eventType": "reservation.rejected",
          "eventVersion": 1,
          "occurredAt": "2026-10-02T10:15:00Z",
          "producer": "inventory-service",
          "correlationId": "0192f0c8-0000-7000-8000-000000000002",
          "causationId": "0192f0c8-0000-7000-8000-000000000001",
          "data": {
            "orderId": "0192f0c8-0000-7000-8000-000000000002",
            "shortages": [ { "productId": "0192f0c8-0000-7000-8000-000000000004", "requested": 2, "available": 1 } ]
          }
        }
        """;

    public const string PaymentSucceeded = """
        {
          "eventId": "0192f0c8-0000-7000-8000-000000000041",
          "eventType": "payment.succeeded",
          "eventVersion": 1,
          "occurredAt": "2026-10-02T10:16:00Z",
          "producer": "payment-service",
          "correlationId": "0192f0c8-0000-7000-8000-000000000002",
          "causationId": "0192f0c8-0000-7000-8000-000000000030",
          "data": {
            "orderId": "0192f0c8-0000-7000-8000-000000000002",
            "paymentId": "0192f0c8-0000-7000-8000-000000000040",
            "amount": { "amount": "25.00", "currency": "EUR" }
          }
        }
        """;

    public const string PaymentFailed = """
        {
          "eventId": "0192f0c8-0000-7000-8000-000000000042",
          "eventType": "payment.failed",
          "eventVersion": 1,
          "occurredAt": "2026-10-02T10:16:00Z",
          "producer": "payment-service",
          "correlationId": "0192f0c8-0000-7000-8000-000000000002",
          "causationId": "0192f0c8-0000-7000-8000-000000000030",
          "data": {
            "orderId": "0192f0c8-0000-7000-8000-000000000002",
            "paymentId": "0192f0c8-0000-7000-8000-000000000040",
            "reason": "Declined"
          }
        }
        """;

    public const string ReservationReleased = """
        {
          "eventId": "0192f0c8-0000-7000-8000-000000000023",
          "eventType": "reservation.released",
          "eventVersion": 1,
          "occurredAt": "2026-10-02T10:17:00Z",
          "producer": "inventory-service",
          "correlationId": "0192f0c8-0000-7000-8000-000000000002",
          "causationId": "0192f0c8-0000-7000-8000-000000000050",
          "data": {
            "orderId": "0192f0c8-0000-7000-8000-000000000002",
            "outcome": "NothingToRelease"
          }
        }
        """;

    public const string PaymentRefunded = """
        {
          "eventId": "0192f0c8-0000-7000-8000-000000000043",
          "eventType": "payment.refunded",
          "eventVersion": 1,
          "occurredAt": "2026-10-02T10:17:00Z",
          "producer": "payment-service",
          "correlationId": "0192f0c8-0000-7000-8000-000000000002",
          "causationId": "0192f0c8-0000-7000-8000-000000000051",
          "data": {
            "orderId": "0192f0c8-0000-7000-8000-000000000002",
            "outcome": "Refunded",
            "paymentId": "0192f0c8-0000-7000-8000-000000000040"
          }
        }
        """;
}
