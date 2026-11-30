using BuildingBlocks.Messaging;
using Order.Application;
using BuildingBlocks.Resilience;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Order.Infrastructure;

public static class ServiceCollectionExtensions
{
    // How often OutboxRelayService polls for undelivered messages - not a
    // documented requirement to be configurable (unlike FR-BSK-02's
    // retention period), so this is a fixed operational constant, same
    // treatment as Basket's RetentionCheckInterval.
    private static readonly TimeSpan OutboxPollInterval = TimeSpan.FromSeconds(2);

    // One consumer group per service (docs/06).
    private const string ConsumerGroupId = "order-service";

    private const string ReservationsTopic = "inventory.reservation.v1";

    private const string PaymentsTopic = "payments.payment.v1";

    public static IServiceCollection AddOrderInfrastructure(
        this IServiceCollection services,
        string connectionString,
        string kafkaBootstrapServers,
        string basketBaseUrl,
        CatalogClientOptions catalogClientOptions,
        SagaSettings sagaSettings)
    {
        services.AddDbContext<OrderDbContext>(options =>
            options.UseNpgsql(connectionString).UseSnakeCaseNamingConvention());

        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IIdempotencyStore, IdempotencyStore>();

        // ADR-0014: JWT propagated per-call (the caller's own token), not a
        // fixed service identity - no Client Credentials handler here.
        services.AddHttpClient<IBasketClient, HttpBasketClient>(client => client.BaseAddress = new Uri(basketBaseUrl))
            .AddMicroMartResilienceHandler("basket");

        // ADR-0014: Order's own Client Credentials identity for Catalog -
        // same shape as Basket.Infrastructure's client, not shared code.
        services.AddHttpClient();
        services.AddSingleton(provider => new ClientCredentialsTokenProvider(
            provider.GetRequiredService<IHttpClientFactory>().CreateClient(),
            catalogClientOptions.TokenEndpoint,
            catalogClientOptions.ClientId,
            catalogClientOptions.ClientSecret,
            provider.GetRequiredService<TimeProvider>()));
        services.AddTransient<ClientCredentialsHandler>();
        services.AddHttpClient<ICatalogClient, HttpCatalogClient>(client => client.BaseAddress = new Uri(catalogClientOptions.BaseUrl))
            .AddHttpMessageHandler<ClientCredentialsHandler>()
            .AddMicroMartResilienceHandler("catalog");

        // Outbox relay (NFR-ARC-03), BuildingBlocks.Messaging. TimeProvider
        // itself is registered by the caller (Order.Api's Program.cs).
        services.AddKafkaProducer(kafkaBootstrapServers);
        services.AddOutboxRelay<OrderDbContext>(new OutboxRelayOptions(OutboxPollInterval, OrderMessageTopics.ByType));

        // Saga orchestrator (docs/07 "Orchestration", ADR-0022): every step
        // goes through OrderTransitionRunner.
        services.AddScoped<OrderTransitionRunner>();
        services.AddScoped<ReservationOutcomeHandler>();
        services.AddScoped<PaymentOutcomeHandler>();
        services.AddSingleton(new SagaOptions(sagaSettings.Timeout));
        services.AddScoped<ExpireOverdueOrdersHandler>();
        services.AddHostedService(provider => new SagaDeadlineService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<TimeProvider>(),
            sagaSettings.SweepInterval,
            provider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<SagaDeadlineService>>()));

        // Inventory and Payment reply on their own topics; other types on
        // them are committed unread (docs/06 dispatch by eventType). Both
        // topics are keyed by orderId, but there is no ordering between
        // topics - each reply is checked against the current saga state.
        services.AddKafkaConsumer(kafkaBootstrapServers, ConsumerGroupId, [ReservationsTopic, PaymentsTopic]);
        services.AddMessageHandler<ReservationOutcomeMessageHandler>(ReservationOutcomeMessageHandler.ReservedEventType);
        services.AddMessageHandler<ReservationOutcomeMessageHandler>(ReservationOutcomeMessageHandler.RejectedEventType);
        services.AddMessageHandler<ReservationOutcomeMessageHandler>(ReservationOutcomeMessageHandler.ReleasedEventType);
        services.AddMessageHandler<PaymentOutcomeMessageHandler>(PaymentOutcomeMessageHandler.SucceededEventType);
        services.AddMessageHandler<PaymentOutcomeMessageHandler>(PaymentOutcomeMessageHandler.FailedEventType);
        services.AddMessageHandler<PaymentOutcomeMessageHandler>(PaymentOutcomeMessageHandler.RefundedEventType);

        return services;
    }
}
