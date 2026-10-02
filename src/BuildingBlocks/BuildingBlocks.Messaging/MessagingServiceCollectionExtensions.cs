using Confluent.Kafka;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace BuildingBlocks.Messaging;

public static class MessagingServiceCollectionExtensions
{
    // One producer for the process lifetime (Confluent.Kafka guidance: the
    // client is thread-safe and expensive to create), shared by the outbox
    // relay and the consumer's DLQ forwarding. TryAdd: both AddOutboxRelay's
    // caller and AddKafkaConsumer need it.
    public static IServiceCollection AddKafkaProducer(this IServiceCollection services, string bootstrapServers)
    {
        services.TryAddSingleton<IProducer<string, string>>(_ =>
            new ProducerBuilder<string, string>(new ProducerConfig { BootstrapServers = bootstrapServers }).Build());
        services.TryAddSingleton<IEventPublisher, KafkaEventPublisher>();
        services.TryAddSingleton<IDeadLetterPublisher, KafkaDeadLetterPublisher>();
        return services;
    }

    // Requires AddKafkaProducer and a registered TimeProvider (the service's
    // Program.cs registers TimeProvider.System).
    public static IServiceCollection AddOutboxRelay<TContext>(this IServiceCollection services, OutboxRelayOptions options)
        where TContext : DbContext
    {
        services.AddHostedService(provider => new OutboxRelayService<TContext>(
            provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<IEventPublisher>(),
            provider.GetRequiredService<TimeProvider>(),
            options,
            provider.GetRequiredService<ILogger<OutboxRelayService<TContext>>>()));
        return services;
    }

    // One consumer group per service (groupId = the service name). Manual
    // commit: KafkaConsumerService commits only after the handler's
    // transaction. Earliest: a brand-new group must not skip events already
    // on the topic before it first connected.
    public static IServiceCollection AddKafkaConsumer(
        this IServiceCollection services, string bootstrapServers, string groupId, IReadOnlyList<string> topics)
    {
        services.AddKafkaProducer(bootstrapServers);
        services.AddSingleton<IConsumer<string, string>>(_ => new ConsumerBuilder<string, string>(new ConsumerConfig
        {
            BootstrapServers = bootstrapServers,
            GroupId = groupId,
            EnableAutoCommit = false,
            AutoOffsetReset = AutoOffsetReset.Earliest,
        }).Build());
        services.AddHostedService(provider => new KafkaConsumerService(
            provider.GetRequiredService<IConsumer<string, string>>(),
            provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<IDeadLetterPublisher>(),
            new KafkaConsumerOptions(topics, KafkaRetryPolicy.Default),
            provider.GetRequiredService<ILogger<KafkaConsumerService>>()));
        return services;
    }

    // The handler for one eventType; types with no handler are skipped.
    public static IServiceCollection AddMessageHandler<THandler>(this IServiceCollection services, string eventType)
        where THandler : class, IMessageHandler =>
        services.AddKeyedScoped<IMessageHandler, THandler>(eventType);
}
