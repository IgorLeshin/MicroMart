using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Order.Infrastructure;

internal sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    // Named explicitly: OrderRepository.AddAsync recognises a lost race by it.
    public const string PrimaryKeyName = "pk_order_idempotency_keys";

    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("order_idempotency_keys");
        builder.HasKey(r => new { r.UserId, r.IdempotencyKey }).HasName(PrimaryKeyName);
        builder.Property(r => r.OrderId).IsRequired();
        builder.Property(r => r.CreatedAt).IsRequired();
    }
}
