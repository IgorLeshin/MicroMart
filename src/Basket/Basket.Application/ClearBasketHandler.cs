namespace Basket.Application;

public sealed class ClearBasketHandler(IBasketRepository repository, TimeProvider timeProvider)
{
    // Always succeeds (FR-BSK-04) - a basket that doesn't exist yet or is
    // already empty is a no-op, not a 404: unlike RemoveBasketItemHandler
    // there's no specific line whose absence would be an error.
    public async Task HandleAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var basket = await repository.GetTrackedByUserIdAsync(userId, cancellationToken);
        if (basket is null)
        {
            return;
        }

        basket.Clear(timeProvider.GetUtcNow());
        await repository.SaveAsync(basket, cancellationToken);
    }
}
