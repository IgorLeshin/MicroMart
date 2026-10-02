using System.Text.Json;

namespace Payment.Infrastructure;

// A missing id binds to Guid.Empty. An empty eventId would be stored in
// processed_messages once and then make every later id-less message look like
// a duplicate - silently dropped (same rule as Order/Inventory, security
// review of phase 6 step 4). Throwing JsonException makes the consumer treat
// it as a poison message: retries, then the DLQ, where it is visible.
internal static class RequiredIds
{
    public static void Ensure(Guid eventId, Guid orderId)
    {
        if (eventId == Guid.Empty)
        {
            throw new JsonException("Envelope eventId is missing or empty.");
        }

        if (orderId == Guid.Empty)
        {
            throw new JsonException("data.orderId is missing or empty.");
        }
    }
}
