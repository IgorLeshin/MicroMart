namespace Order.Infrastructure.Tests;

// Consumed-event fixtures, shaped like docs/api/events/schemas/reservation.*.v1.json;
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
}
