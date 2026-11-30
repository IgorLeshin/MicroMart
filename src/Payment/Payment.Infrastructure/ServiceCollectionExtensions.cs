using BuildingBlocks.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Payment.Application;
using Payment.Infrastructure.Provider;
using Polly;
using Polly.Registry;

namespace Payment.Infrastructure;

public static class ServiceCollectionExtensions
{
    // One consumer group per service (docs/06). payment-api runs exactly one
    // replica (outbox relay without locking, docs/04 HPA).
    private const string ConsumerGroupId = "payment-service";

    // docs/06 "Commands (Kafka)": the saga orchestrator's commands to
    // Payment; Payment is their only consumer (ADR-0022).
    private const string CommandsTopic = "payments.commands.v1";

    // Same fixed operational constant as Order's and Inventory's relay.
    private static readonly TimeSpan OutboxPollInterval = TimeSpan.FromSeconds(2);

    public static IServiceCollection AddPaymentInfrastructure(
        this IServiceCollection services,
        string connectionString,
        string kafkaBootstrapServers,
        FakeProviderSettings initialProviderSettings,
        PaymentProviderResilienceOptions resilienceOptions)
    {
        services.AddDbContext<PaymentDbContext>(options =>
            options.UseNpgsql(connectionString).UseSnakeCaseNamingConvention());

        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<ChargePaymentHandler>();
        services.AddScoped<RefundPaymentHandler>();

        // Singletons: the settings are switchable at runtime and the fake
        // remembers its answers per idempotency key for the process lifetime.
        // Random.Shared: a test lever deciding simulated failures, not
        // anything security-relevant.
        services.AddSingleton(new FakeProviderSettingsStore(initialProviderSettings));
        services.AddSingleton<IPaymentProviderClient>(provider => new FakePaymentProviderClient(
            provider.GetRequiredService<FakeProviderSettingsStore>(), Random.Shared.NextDouble));
        services.AddResiliencePipeline(PaymentProviderResilience.PipelineName, builder =>
            PaymentProviderResilience.Configure(builder, resilienceOptions));
        services.AddSingleton<IPaymentProvider>(provider => new ResilientPaymentProvider(
            provider.GetRequiredService<IPaymentProviderClient>(),
            provider.GetRequiredService<ResiliencePipelineProvider<string>>().GetPipeline(PaymentProviderResilience.PipelineName)));

        // A new topic: the group starts with no history to replay (docs/07
        // "Transition from choreography"); orders.order.v1 is no longer read.
        services.AddKafkaConsumer(kafkaBootstrapServers, ConsumerGroupId, [CommandsTopic]);
        services.AddMessageHandler<ChargePaymentMessageHandler>(ChargePaymentMessageHandler.EventType);
        services.AddMessageHandler<RefundPaymentMessageHandler>(RefundPaymentMessageHandler.EventType);

        // payment.* through the transactional outbox (NFR-ARC-03).
        // TimeProvider is registered by the caller (Payment.Api's Program.cs).
        services.AddOutboxRelay<PaymentDbContext>(new OutboxRelayOptions(OutboxPollInterval, PaymentEventTopics.ByEventType));

        return services;
    }
}
