using BuildingBlocks.Messaging;
using Microsoft.EntityFrameworkCore;
using Payment.Domain;

namespace Payment.Infrastructure;

public sealed class PaymentDbContext(DbContextOptions<PaymentDbContext> options) : DbContext(options)
{
    public DbSet<OrderPayment> Payments => Set<OrderPayment>();
    internal DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    internal DbSet<ProcessedMessage> ProcessedMessages => Set<ProcessedMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PaymentDbContext).Assembly);
        modelBuilder.AddProcessedMessages();
        modelBuilder.AddOutboxMessages();
    }
}
