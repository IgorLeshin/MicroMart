using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Order.Infrastructure;

internal sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("order_idempotency_keys");
        builder.HasKey(r => r.IdempotencyKey);
        builder.Property(r => r.OrderId).IsRequired();
        builder.Property(r => r.CreatedAt).IsRequired();
    }
}
