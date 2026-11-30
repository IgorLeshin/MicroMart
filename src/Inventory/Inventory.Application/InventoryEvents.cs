using System.Globalization;
using System.Text.Json;
using Inventory.Domain;

namespace Inventory.Application;

// Envelopes for the events Inventory publishes (docs/06 envelope rules,
// docs/api/events/schemas/reservation.*.v1.json). correlationId is the
// orderId for every saga event; causationId is the command (reserve-stock,
// release-reservation) this event answers (docs/07 "Orchestration"). Built
// here, next to the decision.
public static class InventoryEvents
{
    public const string ReservationCreatedType = "reservation.created";
    public const string ReservationRejectedType = "reservation.rejected";
    public const string ReservationReleasedType = "reservation.released";

    private const string Producer = "inventory-service";

    public static PendingEvent ReservationCreated(Reservation reservation, Guid causationId, DateTimeOffset now) =>
        Build(ReservationCreatedType, reservation.OrderId, causationId, now, new
        {
            orderId = reservation.OrderId,
            items = reservation.Items.Select(i => new { productId = i.ProductId, quantity = i.Quantity }),
        });

    public static PendingEvent ReservationRejected(
        Guid orderId, IReadOnlyList<StockShortage> shortages, Guid causationId, DateTimeOffset now) =>
        Build(ReservationRejectedType, orderId, causationId, now, new
        {
            orderId,
            shortages = shortages.Select(s => new { productId = s.ProductId, requested = s.Requested, available = s.Available }),
        });

    // The answer to every release-reservation, including "there was nothing
    // to release" - the orchestrator waits for it to finish compensating.
    public static PendingEvent ReservationReleased(
        Guid orderId, ReleaseReservationOutcome outcome, Guid causationId, DateTimeOffset now) =>
        Build(ReservationReleasedType, orderId, causationId, now, new
        {
            orderId,
            outcome = outcome switch
            {
                ReleaseReservationOutcome.Released => "Released",
                ReleaseReservationOutcome.NothingToRelease => "NothingToRelease",
                _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "A duplicate is not answered again."),
            },
        });

    private static PendingEvent Build(string eventType, Guid orderId, Guid causationId, DateTimeOffset now, object data)
    {
        var eventId = Guid.CreateVersion7(now);
        var payload = JsonSerializer.Serialize(new
        {
            eventId,
            eventType,
            eventVersion = 1,
            occurredAt = now,
            producer = Producer,
            correlationId = orderId,
            causationId,
            data,
        });

        return new PendingEvent(eventId, eventType, orderId.ToString("D", CultureInfo.InvariantCulture), payload);
    }
}
