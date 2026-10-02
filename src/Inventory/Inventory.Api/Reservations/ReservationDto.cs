namespace Inventory.Api.Reservations;

// inventory.openapi.yaml components.schemas.Reservation.
public sealed record ReservationDto(
    Guid OrderId, string Status, IReadOnlyList<ReservationItemDto> Items, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public sealed record ReservationItemDto(Guid ProductId, int Quantity);
