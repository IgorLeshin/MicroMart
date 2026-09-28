using Confluent.Kafka;
using Inventory.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Inventory.Infrastructure;

public static class ServiceCollectionExtensions
{
    // Fixed, not configurable - one consumer group per service is the only
    // topology this phase needs (no horizontal scaling of inventory-api yet).
    private const string ConsumerGroupId = "inventory-service";

    public static IServiceCollection AddInventoryInfrastructure(
        this IServiceCollection services, string connectionString, string kafkaBootstrapServers)
    {
        services.AddDbContext<InventoryDbContext>(options =>
            options.UseNpgsql(connectionString).UseSnakeCaseNamingConvention());

        services.AddScoped<IStockRepository, StockRepository>();
        services.AddScoped<ApplyOrderCreatedHandler>();

        // One consumer for the process lifetime, same singleton-client
        // reasoning as Order.Infrastructure's IProducer<string,string>.
        // EnableAutoCommit false: OrderCreatedConsumerService commits the
        // offset itself, only after the DB write (dedupe + decrement) that
        // offset represents has actually committed (NFR-ARC-04). Earliest:
        // a fresh consumer group must not silently skip events already on
        // the topic before this group first connects.
        services.AddSingleton<IConsumer<string, string>>(_ => new ConsumerBuilder<string, string>(new ConsumerConfig
        {
            BootstrapServers = kafkaBootstrapServers,
            GroupId = ConsumerGroupId,
            EnableAutoCommit = false,
            AutoOffsetReset = AutoOffsetReset.Earliest,
        }).Build());

        // One producer for the process lifetime, same reasoning as
        // Order.Infrastructure's IProducer<string,string> registration - used
        // only to forward poison messages to orders.order.v1.dlq
        // (docs/06, KafkaRetryPolicy.MaxAttempts).
        services.AddSingleton<IProducer<string, string>>(_ =>
            new ProducerBuilder<string, string>(new ProducerConfig { BootstrapServers = kafkaBootstrapServers }).Build());
        services.AddSingleton<IDeadLetterPublisher, KafkaDeadLetterPublisher>();

        services.AddHostedService<OrderCreatedConsumerService>();

        return services;
    }
}
