using Inventory.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure;

public sealed class ReservationConfiguration : IEntityTypeConfiguration<Reservation>
{
    public void Configure(EntityTypeBuilder<Reservation> builder)
    {
        builder.ToTable("reservations");

        // One reservation per order (docs/07): the primary key itself rejects
        // a second one, even from two consumers racing on the same order.
        builder.HasKey(r => r.OrderId);
        builder.Property(r => r.OrderId).ValueGeneratedNever();
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(r => r.CreatedAt).IsRequired();
        builder.Property(r => r.UpdatedAt).IsRequired();

        // Owned lines, same pattern as Order.Infrastructure's order_items.
        builder.OwnsMany(r => r.Items, items =>
        {
            items.ToTable("reservation_items", t => t.HasCheckConstraint("ck_reservation_items_quantity_positive", "quantity > 0"));
            items.WithOwner().HasForeignKey("order_id");
            items.HasKey("order_id", nameof(ReservationItem.ProductId));
            items.Property(i => i.ProductId).ValueGeneratedNever();
            items.Property(i => i.Quantity).IsRequired();
        });

        builder.Navigation(r => r.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
