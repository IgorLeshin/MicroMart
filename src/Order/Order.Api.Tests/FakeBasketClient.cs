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
    private readonly Dictionary<string, Func<Task>> _hooksByToken = [];

    public void SeedBasket(string bearerToken, params BasketLine[] lines) => _basketsByToken[bearerToken] = [.. lines];

    // Simulates Basket being fully down for this caller (docs/04 Polly
    // section) - CreateOrderHandler must see a DependencyUnavailableException,
    // not a normal (possibly empty) response.
    public void SeedUnavailable(string bearerToken) => _unavailableTokens.Add(bearerToken);

    public bool WasCleared(string bearerToken) => _clearedTokens.Contains(bearerToken);

    // Runs in every GetBasketItemsAsync of this caller before the basket is
    // read - after CreateOrderHandler looked the idempotency key up and
    // before it saved anything. Lets a test stage a lost race.
    public void OnGetBasket(string bearerToken, Func<Task> hook) => _hooksByToken[bearerToken] = hook;

    public async Task<IReadOnlyList<BasketLine>> GetBasketItemsAsync(string bearerToken, CancellationToken cancellationToken)
    {
        if (_hooksByToken.TryGetValue(bearerToken, out var hook))
        {
            await hook();
        }

        if (_unavailableTokens.Contains(bearerToken))
        {
            throw new DependencyUnavailableException("basket", new HttpRequestException("Simulated Basket outage."));
        }

        return _basketsByToken.GetValueOrDefault(bearerToken, []);
    }

    public Task ClearBasketAsync(string bearerToken, CancellationToken cancellationToken)
    {
        _clearedTokens.Add(bearerToken);
        _basketsByToken.Remove(bearerToken);
        return Task.CompletedTask;
    }
}
