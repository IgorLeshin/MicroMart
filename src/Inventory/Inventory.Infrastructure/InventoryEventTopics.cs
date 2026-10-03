using Inventory.Application;

namespace Inventory.Infrastructure;

// docs/06: <domain>.<aggregate>.v<N>. Which topic each outbox message Type
// goes to - the relay leaves a Type missing here unprocessed. Public so a
// test can check that every type InventoryEvents builds has a topic.
public static class InventoryEventTopics
{
    public const string Reservations = "inventory.reservation.v1";

    public static readonly IReadOnlyDictionary<string, string> ByEventType = new Dictionary<string, string>
    {
        [InventoryEvents.ReservationCreatedType] = Reservations,
        [InventoryEvents.ReservationRejectedType] = Reservations,
        [InventoryEvents.ReservationReleasedType] = Reservations,
    };
}
