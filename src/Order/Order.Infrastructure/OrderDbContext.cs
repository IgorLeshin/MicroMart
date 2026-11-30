using BuildingBlocks.Messaging;
using Order.Domain;
using Microsoft.EntityFrameworkCore;

namespace Order.Infrastructure;

public sealed class OrderDbContext(DbContextOptions<OrderDbContext> options) : DbContext(options)
{
    public DbSet<CustomerOrder> Orders => Set<CustomerOrder>();

    // Saga orchestrator state (docs/07 "Orchestration", ADR-0022).
    public DbSet<OrderSaga> Sagas => Set<OrderSaga>();
    internal DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    internal DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();
    internal DbSet<ProcessedMessage> ProcessedMessages => Set<ProcessedMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(OrderDbContext).Assembly);
        modelBuilder.AddOutboxMessages();

        // Since phase 6 Order consumes too (reservation.*, payment.*, docs/07).
        modelBuilder.AddProcessedMessages();
    }
}
