using Basket.Domain;

namespace Basket.Application;

public sealed class RemoveBasketItemHandler(IBasketRepository repository, TimeProvider timeProvider)
{
    public async Task<CustomerBasket?> HandleAsync(Guid userId, Guid productId, CancellationToken cancellationToken = default)
    {
        var basket = await repository.GetByUserIdAsync(userId, cancellationToken);
        if (basket is null)
        {
            return null;
        }

        if (!basket.RemoveItem(productId, timeProvider.GetUtcNow()))
        {
            return null;
        }

        await repository.SaveAsync(basket, cancellationToken);
        return basket;
    }
}
