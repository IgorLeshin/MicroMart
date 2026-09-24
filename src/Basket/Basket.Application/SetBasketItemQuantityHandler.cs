using Basket.Domain;

namespace Basket.Application;

public sealed class SetBasketItemQuantityHandler(IBasketRepository repository, TimeProvider timeProvider)
{
    // Null both when the user has no basket at all and when the basket
    // exists but doesn't have this product - either way the Api renders 404
    // (matching Catalog's HideAsync/ShowAsync not-found handling).
    public async Task<CustomerBasket?> HandleAsync(
        Guid userId, Guid productId, SetBasketItemQuantityCommand command, CancellationToken cancellationToken = default)
    {
        // GetTrackedByUserIdAsync, not GetByUserIdAsync: this basket gets
        // mutated and saved below (see IBasketRepository's docs).
        var basket = await repository.GetTrackedByUserIdAsync(userId, cancellationToken);
        if (basket is null)
        {
            return null;
        }

        if (!basket.SetItemQuantity(productId, command.Quantity, timeProvider.GetUtcNow()))
        {
            return null;
        }

        await repository.SaveAsync(basket, cancellationToken);
        return basket;
    }
}
