using BuildingBlocks.Messaging;
using Inventory.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Inventory.Infrastructure;

public static class ServiceCollectionExtensions
{
    // One consumer group per service. inventory-api runs exactly one replica
    // since phase 6 (outbox relay without locking, docs/04 HPA); the group id
    // stays so a future scale-out splits partitions instead of duplicating.
    private const string ConsumerGroupId = "inventory-service";

    private const string OrdersTopic = "orders.order.v1";

    // Same fixed operational constant as Order's relay.
    private static readonly TimeSpan OutboxPollInterval = TimeSpan.FromSeconds(2);

    public static IServiceCollection AddInventoryInfrastructure(
        this IServiceCollection services, string connectionString, string kafkaBootstrapServers)
    {
        services.AddDbContext<InventoryDbContext>(options =>
            options.UseNpgsql(connectionString).UseSnakeCaseNamingConvention());

        services.AddScoped<IStockRepository, StockRepository>();
        services.AddScoped<IReservationRepository, ReservationRepository>();
        services.AddScoped<ReserveStockHandler>();
        services.AddScoped<ReleaseReservationHandler>();

        // docs/06 dispatch by eventType: order.confirmed (Payment's) is
        // committed unread here.
        services.AddKafkaConsumer(kafkaBootstrapServers, ConsumerGroupId, [OrdersTopic]);
        services.AddMessageHandler<OrderCreatedMessageHandler>(OrderCreatedMessageHandler.EventType);
        services.AddMessageHandler<OrderCancelledMessageHandler>(OrderCancelledMessageHandler.EventType);

        // reservation.* through the transactional outbox (NFR-ARC-03).
        // TimeProvider is registered by the caller (Inventory.Api's Program.cs).
        services.AddOutboxRelay<InventoryDbContext>(new OutboxRelayOptions(OutboxPollInterval, InventoryEventTopics.ByEventType));

        return services;
    }
}
