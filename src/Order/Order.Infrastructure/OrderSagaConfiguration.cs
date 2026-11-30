using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Order.Domain;

namespace Order.Infrastructure;

// order_sagas (docs/07 "Orchestration"): one row per order, in the same
// database as orders, so a saga step and the order transition commit
// together (ADR-0022, 3a).
public sealed class OrderSagaConfiguration : IEntityTypeConfiguration<OrderSaga>
{
    public void Configure(EntityTypeBuilder<OrderSaga> builder)
    {
        builder.ToTable("order_sagas");
        builder.HasKey(s => s.OrderId);
        builder.Property(s => s.OrderId).ValueGeneratedNever();
        builder.Property(s => s.State).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(s => s.ReleasePending).IsRequired();
        builder.Property(s => s.RefundPending).IsRequired();
        builder.Property(s => s.CreatedAt).IsRequired();
        builder.Property(s => s.UpdatedAt).IsRequired();

        // Same reason as orders: replies, the deadline and HTTP can step the
        // same saga at once - and some steps (compensation confirmations)
        // change only this row, so it needs its own row version (xmin).
        builder.Property<uint>("Version").IsRowVersion();

        // FR-ORD-07 sweep: WHERE state IN (Reserving, Charging) AND created_at < cutoff.
        // The stuck-compensation query filters by state first too.
        builder.HasIndex(s => new { s.State, s.CreatedAt });

        // Not a navigation from CustomerOrder: the saga is its own aggregate,
        // tied to the order only by id (and this FK, so no orphan rows).
        builder.HasOne<CustomerOrder>().WithOne().HasForeignKey<OrderSaga>(s => s.OrderId);
    }
}
