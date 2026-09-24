using Basket.Domain;

namespace Basket.Application;

// Port (ADR-0017 dependency-inversion): implemented by Basket.Infrastructure,
// called by the handlers below. Application never references Infrastructure.
//
// No GetByIdAsync/basket-id lookup at all - a basket is only ever addressed
// by userId (the JWT `sub` claim, ADR-0014), which is what makes "you can't
// read someone else's basket" structural rather than an authorization check
// that could be gotten wrong.
public interface IBasketRepository
{
    Task<CustomerBasket?> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken);

    // Returns false, not throw, if a concurrent request already created this
    // user's basket (the unique index on user_id loses the race for one of
    // two near-simultaneous first-touch requests, e.g. GET /basket and
    // POST /basket/items racing on page load) - callers re-read via
    // GetByUserIdAsync instead of surfacing a raw 500 for an entirely
    // legitimate concurrent request (code-reviewer/security-reviewer finding).
    Task<bool> AddAsync(CustomerBasket basket, CancellationToken cancellationToken);

    // Persists mutations made to an already-tracked basket retrieved via
    // GetByUserIdAsync in the same handler call.
    Task SaveAsync(CustomerBasket basket, CancellationToken cancellationToken);
}
