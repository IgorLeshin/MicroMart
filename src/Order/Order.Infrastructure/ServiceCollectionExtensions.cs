using Confluent.Kafka;
using Order.Application;
using BuildingBlocks.Resilience;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Order.Infrastructure;

public static class ServiceCollectionExtensions
{
    // How often OutboxRelayService polls for undelivered messages - not a
    // documented requirement to be configurable (unlike FR-BSK-02's
    // retention period), so this is a fixed operational constant, same
    // treatment as Basket's RetentionCheckInterval.
    private static readonly TimeSpan OutboxPollInterval = TimeSpan.FromSeconds(2);

    public static IServiceCollection AddOrderInfrastructure(
        this IServiceCollection services,
        string connectionString,
        string kafkaBootstrapServers,
        string basketBaseUrl,
        CatalogClientOptions catalogClientOptions)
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

        // One producer for the process lifetime (ADR-0016/Confluent.Kafka
        // guidance - the client is thread-safe and expensive to create per
        // call); disposed by the DI container at shutdown like any other
        // IDisposable singleton.
        services.AddSingleton<IProducer<string, string>>(_ =>
            new ProducerBuilder<string, string>(new ProducerConfig { BootstrapServers = kafkaBootstrapServers }).Build());
        services.AddSingleton<IEventPublisher, KafkaEventPublisher>();

        // TimeProvider itself is registered by the caller (Order.Api's
        // Program.cs), same pattern as Basket's retention cleanup service.
        services.AddHostedService(provider => new OutboxRelayService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<IEventPublisher>(),
            provider.GetRequiredService<TimeProvider>(),
            OutboxPollInterval,
            provider.GetRequiredService<ILogger<OutboxRelayService>>()));

        return services;
    }
}
