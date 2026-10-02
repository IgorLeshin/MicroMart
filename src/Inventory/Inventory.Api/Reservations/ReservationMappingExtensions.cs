using Inventory.Domain;

namespace Inventory.Api.Reservations;

public static class ReservationMappingExtensions
{
    public static ReservationDto ToDto(this Reservation reservation) => new(
        reservation.OrderId,
        reservation.Status.ToString(),
        reservation.Items.Select(i => new ReservationItemDto(i.ProductId, i.Quantity)).ToList(),
        reservation.CreatedAt,
        reservation.UpdatedAt);
}
