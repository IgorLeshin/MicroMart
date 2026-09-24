using Basket.Domain;

namespace Basket.Application;

public sealed class GetBasketHandler(IBasketRepository repository, TimeProvider timeProvider)
{
    // Never returns null and never 404s at the Api layer (contract:
    // getBasket) - a user who hasn't added anything yet gets a freshly
    // created, persisted empty basket rather than an error.
    public async Task<CustomerBasket> HandleAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var basket = await repository.GetByUserIdAsync(userId, cancellationToken);
        if (basket is not null)
        {
            return basket;
        }

        var created = CustomerBasket.CreateEmpty(userId, timeProvider.GetUtcNow());
        if (await repository.AddAsync(created, cancellationToken))
        {
            return created;
        }

        // Lost a race to create this user's first basket (two near-simultaneous
        // first-touch requests) - the winner's row exists now; read it instead
        // of surfacing the unique-constraint conflict as a 500.
        return await repository.GetByUserIdAsync(userId, cancellationToken)
            ?? throw new InvalidOperationException("Basket insert lost a unique-constraint race, but no basket was found on retry.");
    }
}
