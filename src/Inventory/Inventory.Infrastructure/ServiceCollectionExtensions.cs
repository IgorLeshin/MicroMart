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

    // docs/06 "Commands (Kafka)": the saga orchestrator's commands to
    // Inventory; Inventory is their only consumer (ADR-0022).
    private const string CommandsTopic = "inventory.commands.v1";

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

        // A new topic: the group starts with no history to replay (docs/07
        // "Transition from choreography"); orders.order.v1 is no longer read.
        services.AddKafkaConsumer(kafkaBootstrapServers, ConsumerGroupId, [CommandsTopic]);
        services.AddMessageHandler<ReserveStockMessageHandler>(ReserveStockMessageHandler.EventType);
        services.AddMessageHandler<ReleaseReservationMessageHandler>(ReleaseReservationMessageHandler.EventType);

        // reservation.* replies through the transactional outbox (NFR-ARC-03).
        // TimeProvider is registered by the caller (Inventory.Api's Program.cs).
        services.AddOutboxRelay<InventoryDbContext>(new OutboxRelayOptions(OutboxPollInterval, InventoryEventTopics.ByEventType));

        return services;
    }
}
