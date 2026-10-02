using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildingBlocks.Messaging;

// Maps the shared messaging tables into a service's own DbContext
// (OnModelCreating). Table and column shapes are exactly what Order
// (outbox_messages, phase 3) and Inventory (processed_messages, phase 3)
// already had, so moving the entities here needs no migration in either.
// Column names come out snake_case through each service's
// UseSnakeCaseNamingConvention, same as every other table.
public static class ModelBuilderExtensions
{
    public static ModelBuilder AddOutboxMessages(this ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfiguration(new OutboxMessageConfiguration());

    public static ModelBuilder AddProcessedMessages(this ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfiguration(new ProcessedMessageConfiguration());

    private sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
    {
        public void Configure(EntityTypeBuilder<OutboxMessage> builder)
        {
            builder.ToTable("outbox_messages");
            builder.HasKey(m => m.Id);
            builder.Property(m => m.Type).HasMaxLength(200).IsRequired();
            builder.Property(m => m.Key).HasMaxLength(200).IsRequired();
            builder.Property(m => m.Payload).IsRequired();
            builder.Property(m => m.OccurredAt).IsRequired();

            // The relay polls WHERE processed_at IS NULL - keep that scan cheap.
            builder.HasIndex(m => m.ProcessedAt);
        }
    }

    private sealed class ProcessedMessageConfiguration : IEntityTypeConfiguration<ProcessedMessage>
    {
        public void Configure(EntityTypeBuilder<ProcessedMessage> builder)
        {
            builder.ToTable("processed_messages");
            builder.HasKey(m => m.EventId);
            builder.Property(m => m.ProcessedAt).IsRequired();
        }
    }
}
