namespace Order.Application;

// Thrown by IBasketClient/ICatalogClient's real (HTTP) implementations when
// the dependency is unreachable after retries or its circuit breaker is open
// (docs/04 Polly section) - CreateOrderHandler maps this to a 503, distinct
// from BasketEmpty/ItemUnavailable (the dependency answered, just with an
// outcome that fails a business rule).
public sealed class DependencyUnavailableException(string dependencyName, Exception innerException)
    : Exception($"Dependency '{dependencyName}' is unavailable.", innerException)
{
    public string DependencyName { get; } = dependencyName;
}
