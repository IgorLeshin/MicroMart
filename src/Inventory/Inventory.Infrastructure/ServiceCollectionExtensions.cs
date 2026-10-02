using BuildingBlocks.Messaging;
using Inventory.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Inventory.Infrastructure;

public static class ServiceCollectionExtensions
{
    // One consumer group per service; replicas of inventory-api (HPA, phase
    // 5) share it and split the topic's partitions.
    private const string ConsumerGroupId = "inventory-service";

    private const string OrdersTopic = "orders.order.v1";

    public static IServiceCollection AddInventoryInfrastructure(
        this IServiceCollection services, string connectionString, string kafkaBootstrapServers)
    {
        services.AddDbContext<InventoryDbContext>(options =>
            options.UseNpgsql(connectionString).UseSnakeCaseNamingConvention());

        services.AddScoped<IStockRepository, StockRepository>();
        services.AddScoped<ApplyOrderCreatedHandler>();

        // docs/06 "Диспетчеризация по eventType": only order.created has a
        // handler; every other type on orders.order.v1 is committed unread.
        services.AddKafkaConsumer(kafkaBootstrapServers, ConsumerGroupId, [OrdersTopic]);
        services.AddMessageHandler<OrderCreatedMessageHandler>(OrderCreatedMessageHandler.EventType);

        return services;
    }
}
