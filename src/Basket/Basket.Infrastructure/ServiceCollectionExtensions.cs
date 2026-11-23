using Basket.Application;
using BuildingBlocks.Resilience;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Basket.Infrastructure;

public static class ServiceCollectionExtensions
{
    // How often BasketRetentionCleanupService sweeps for stale baskets - not
    // part of FR-BSK-02's "configurable" clause (that's retentionPeriod
    // below); daily is proportionate for a background job whose only
    // consequence of running late is a slightly longer-lived row.
    private static readonly TimeSpan RetentionCheckInterval = TimeSpan.FromHours(24);

    public static IServiceCollection AddBasketInfrastructure(
        this IServiceCollection services,
        string connectionString,
        string redisConnectionString,
        TimeSpan retentionPeriod,
        CatalogClientOptions catalogClientOptions)
    {
        services.AddDbContext<BasketDbContext>(options =>
            options.UseNpgsql(connectionString).UseSnakeCaseNamingConvention());

        // FR-BSK-03/05, ADR-0014: a plain, unnamed HttpClient for the token
        // provider's own POST to Keycloak - AddHttpClient<ICatalogClient, ...>
        // below is for calls to Catalog itself, a separate concern.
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

        // FR-BSK-02/ADR-0006: Redis is a read cache in front of Postgres, not
        // a second source of truth - CachedBasketRepository is the only
        // thing that talks to it, wrapping the real, EF-Core-backed
        // BasketRepository (registered concretely so the decorator can take
        // a dependency on it without a self-referential IBasketRepository cycle).
        // NFR-REL-03: BasketRedisConfiguration makes the client fail fast, so a
        // Redis outage degrades to Postgres-only instead of 5 s waits.
        services.AddStackExchangeRedisCache(options =>
            options.ConfigurationOptions = BasketRedisConfiguration.Create(redisConnectionString));
        services.AddScoped<BasketRepository>();
        services.AddScoped<IBasketRepository, CachedBasketRepository>();

        // TimeProvider itself is registered by the caller (Basket.Api's
        // Program.cs, alongside the handlers that already take it) - not
        // duplicated here.
        services.AddHostedService(provider => new BasketRetentionCleanupService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<TimeProvider>(),
            retentionPeriod,
            RetentionCheckInterval,
            provider.GetRequiredService<ILogger<BasketRetentionCleanupService>>()));

        return services;
    }
}
