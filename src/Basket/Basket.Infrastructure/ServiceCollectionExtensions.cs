using Basket.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Basket.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddBasketInfrastructure(this IServiceCollection services, string connectionString, string redisConnectionString)
    {
        services.AddDbContext<BasketDbContext>(options =>
            options.UseNpgsql(connectionString).UseSnakeCaseNamingConvention());

        // FR-BSK-02/ADR-0006: Redis is a read cache in front of Postgres, not
        // a second source of truth - CachedBasketRepository is the only
        // thing that talks to it, wrapping the real, EF-Core-backed
        // BasketRepository (registered concretely so the decorator can take
        // a dependency on it without a self-referential IBasketRepository cycle).
        services.AddStackExchangeRedisCache(options => options.Configuration = redisConnectionString);
        services.AddScoped<BasketRepository>();
        services.AddScoped<IBasketRepository, CachedBasketRepository>();

        return services;
    }
}
