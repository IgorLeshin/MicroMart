using Basket.Domain;

namespace Basket.Application;

public sealed class AddBasketItemHandler(IBasketRepository repository, TimeProvider timeProvider)
{
    // Null signals "this add would push the product's quantity in the
    // basket past QuantityLimits.Max" (code-reviewer HIGH finding:
    // AddBasketItemCommandValidator only sees the incoming quantity, not the
    // basket's current state, so it cannot catch the combined-total case -
    // the Api layer renders this null as 400, same "expected outcome, not a
    // crash" shape SetBasketItemQuantityHandler/RemoveBasketItemHandler
    // already use for "not found").
    public async Task<CustomerBasket?> HandleAsync(Guid userId, AddBasketItemCommand command, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        // GetTrackedByUserIdAsync, not GetByUserIdAsync: this basket may get
        // mutated and saved below, and only the tracked variant guarantees
        // that SaveAsync actually persists it (see IBasketRepository's docs).
        var basket = await repository.GetTrackedByUserIdAsync(userId, cancellationToken);

        if (basket is null)
        {
            var created = CustomerBasket.CreateEmpty(userId, now);
            if (!TryAddItem(created, command, now))
            {
                return null;
            }

            if (await repository.AddAsync(created, cancellationToken))
            {
                return created;
            }

            // Lost a race to create this user's first basket (e.g. GET
            // /basket and this POST both racing on page load) - fall
            // through to the "existing basket" path against the winner's row.
            basket = await repository.GetTrackedByUserIdAsync(userId, cancellationToken)
                ?? throw new InvalidOperationException("Basket insert lost a unique-constraint race, but no basket was found on retry.");
        }

        if (!TryAddItem(basket, command, now))
        {
            return null;
        }

        await repository.SaveAsync(basket, cancellationToken);
        return basket;
    }

    private static bool TryAddItem(CustomerBasket basket, AddBasketItemCommand command, DateTimeOffset now)
    {
        try
        {
            basket.AddItem(command.ProductId, command.Quantity, now);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }
}
