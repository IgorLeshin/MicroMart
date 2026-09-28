using Order.Application;

namespace Order.Api.Tests;

// Test double for IBasketClient - no real Basket service in these tests,
// same reasoning as Basket.Api.Tests' own FakeCatalogClient. Keyed by the
// raw bearer token string (== "Bearer " + TestJwt.CreateAccessToken(userId)
// in these tests) so different callers can have different seeded baskets.
public sealed class FakeBasketClient : IBasketClient
{
    private readonly Dictionary<string, List<BasketLine>> _basketsByToken = [];
    private readonly HashSet<string> _clearedTokens = [];
    private readonly HashSet<string> _unavailableTokens = [];

    public void SeedBasket(string bearerToken, params BasketLine[] lines) => _basketsByToken[bearerToken] = [.. lines];

    // Simulates Basket being fully down for this caller (docs/04 Polly
    // section) - CreateOrderHandler must see a DependencyUnavailableException,
    // not a normal (possibly empty) response.
    public void SeedUnavailable(string bearerToken) => _unavailableTokens.Add(bearerToken);

    public bool WasCleared(string bearerToken) => _clearedTokens.Contains(bearerToken);

    public Task<IReadOnlyList<BasketLine>> GetBasketItemsAsync(string bearerToken, CancellationToken cancellationToken)
    {
        if (_unavailableTokens.Contains(bearerToken))
        {
            throw new DependencyUnavailableException("basket", new HttpRequestException("Simulated Basket outage."));
        }

        return Task.FromResult<IReadOnlyList<BasketLine>>(_basketsByToken.GetValueOrDefault(bearerToken, []));
    }

    public Task ClearBasketAsync(string bearerToken, CancellationToken cancellationToken)
    {
        _clearedTokens.Add(bearerToken);
        _basketsByToken.Remove(bearerToken);
        return Task.CompletedTask;
    }
}
