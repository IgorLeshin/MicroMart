using System.Text.Json;
using Inventory.Application;

namespace Inventory.Infrastructure;

// Parses release-reservation (docs/api/events/schemas/release-reservation.v1.json).
// data.reason is not read: Inventory releases a held reservation whatever the
// reason was (docs/07).
public static class ReleaseReservationCommandParser
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static ReleaseReservationCommand Parse(string json)
    {
        var envelope = JsonSerializer.Deserialize<ReleaseReservationEnvelope>(json, JsonOptions)
            ?? throw new JsonException("release-reservation payload deserialized to null.");
        var data = envelope.Data ?? throw new JsonException("release-reservation has no data.");
        RequiredIds.Ensure(envelope.EventId, data.OrderId);

        return new ReleaseReservationCommand(envelope.EventId, data.OrderId);
    }

    private sealed record ReleaseReservationEnvelope(Guid EventId, ReleaseReservationDataDto? Data);

    private sealed record ReleaseReservationDataDto(Guid OrderId);
}
