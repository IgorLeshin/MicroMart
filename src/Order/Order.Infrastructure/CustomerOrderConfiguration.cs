using Order.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Order.Infrastructure;

public sealed class CustomerOrderConfiguration : IEntityTypeConfiguration<CustomerOrder>
{
    public void Configure(EntityTypeBuilder<CustomerOrder> builder)
    {
        builder.ToTable("orders");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.UserId).IsRequired();
        builder.Property(o => o.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(o => o.CreatedAt).IsRequired();
        builder.Property(o => o.CancellationReason).HasConversion<string>().HasMaxLength(20);

        // docs/07: the reservation consumer, the saga deadline and HTTP
        // cancel/complete can transition the same order at once. PostgreSQL
        // system column xmin changes on every UPDATE of the row, so it works
        // as a free row version - no column to add, no value to maintain.
        builder.Property<uint>("Version").IsRowVersion();

        // FR-ORD-07 sweep: WHERE status IN (Created, Confirmed) AND created_at < cutoff.
        builder.HasIndex(o => new { o.Status, o.CreatedAt });

        // Money as an owned type, not EF's newer ComplexProperty (the form
        // Catalog.Infrastructure.ProductConfiguration uses for Price): a CLR
        // type cannot be mapped as both a complex type and an owned entity
        // type in the same model, and OrderItem.UnitPrice below needs the
        // owned-type form (nested inside an owned collection) - so
        // TotalAmount uses the same form for consistency within this context.
        builder.OwnsOne(o => o.TotalAmount, total =>
        {
            total.Property(m => m.Amount).HasColumnName("total_amount").HasPrecision(18, 2);
            total.Property(m => m.Currency).HasColumnName("total_amount_currency").HasMaxLength(3);
        });

        // Snapshot lines (ADR-0013) - owned, not a separate aggregate, same
        // pattern as Basket.Infrastructure.CustomerBasketConfiguration's BasketItem.
        builder.OwnsMany(o => o.Items, items =>
        {
            items.ToTable("order_items");
            items.WithOwner().HasForeignKey("order_id");
            items.HasKey("order_id", nameof(OrderItem.ProductId));
            items.Property(i => i.ProductId).ValueGeneratedNever();
            items.Property(i => i.ProductName).HasMaxLength(200).IsRequired();
            items.Property(i => i.Quantity).IsRequired();

            items.OwnsOne(i => i.UnitPrice, price =>
            {
                price.Property(m => m.Amount).HasColumnName("unit_price").HasPrecision(18, 2);
                price.Property(m => m.Currency).HasColumnName("unit_price_currency").HasMaxLength(3);
            });
        });

        builder.Navigation(o => o.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
