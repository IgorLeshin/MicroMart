using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Payment.Domain;

namespace Payment.Infrastructure;

public sealed class OrderPaymentConfiguration : IEntityTypeConfiguration<OrderPayment>
{
    public void Configure(EntityTypeBuilder<OrderPayment> builder)
    {
        // failure_reason is set exactly for Failed (payment.openapi.yaml) -
        // the domain guarantees it, the CHECK keeps the table honest too.
        builder.ToTable("payments", t => t.HasCheckConstraint(
            "ck_payments_failure_reason_only_when_failed", "(status = 'Failed') = (failure_reason IS NOT NULL)"));

        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();

        // One payment per order (docs/07): two consumers charging the same
        // order concurrently - the second insert fails here, its message is
        // retried and finds the payment.
        builder.HasIndex(p => p.OrderId).IsUnique();

        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(p => p.FailureReason).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.CreatedAt).IsRequired();
        builder.Property(p => p.UpdatedAt).IsRequired();

        // Same owned Money form as Order's total_amount.
        builder.OwnsOne(p => p.Amount, amount =>
        {
            amount.Property(m => m.Amount).HasColumnName("amount").HasPrecision(18, 2);
            amount.Property(m => m.Currency).HasColumnName("currency").HasMaxLength(3);
        });
        builder.Navigation(p => p.Amount).IsRequired();

        // Optimistic concurrency on PostgreSQL's system column xmin (changes
        // on every UPDATE), same as Order: two refunds of one payment - the
        // loser's UPDATE matches 0 rows and is retried by the consumer.
        builder.Property<uint>("Version").IsRowVersion();
    }
}
