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
    // Cache-aside (ADR-0006) - for rendering a basket to the caller, nothing
    // else. The Postgres-backed implementation returns a freshly-tracked
    // entity same as GetTrackedByUserIdAsync below, but CachedBasketRepository
    // may return one reconstructed from a Redis JSON snapshot instead, which
    // is NOT tracked by any DbContext. Never pass this method's result to
    // AddAsync/SaveAsync - a subsequent SaveChangesAsync on an untracked
    // entity is a silent no-op in EF Core, not an error (code-reviewer
    // CRITICAL finding: this is exactly how a cache-warmed write used to
    // lose data with no exception anywhere in the chain).
    Task<CustomerBasket?> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken);

    // Always reads Postgres directly, never Redis - the only read method
    // safe to mutate-then-pass-to-SaveAsync, because it's guaranteed to
    // return an entity tracked by the DbContext this same request's
    // handler will go on to call SaveAsync through.
    Task<CustomerBasket?> GetTrackedByUserIdAsync(Guid userId, CancellationToken cancellationToken);

    // Returns false, not throw, if a concurrent request already created this
    // user's basket (the unique index on user_id loses the race for one of
    // two near-simultaneous first-touch requests, e.g. GET /basket and
    // POST /basket/items racing on page load) - callers re-read via
    // GetTrackedByUserIdAsync instead of surfacing a raw 500 for an entirely
    // legitimate concurrent request (code-reviewer/security-reviewer finding).
    Task<bool> AddAsync(CustomerBasket basket, CancellationToken cancellationToken);

    // Persists mutations made to an already-tracked basket retrieved via
    // GetTrackedByUserIdAsync in the same handler call.
    Task SaveAsync(CustomerBasket basket, CancellationToken cancellationToken);

    // FR-BSK-02: baskets untouched since before this cutoff are purged from
    // Postgres (the source of truth) - "updated" here means
    // CustomerBasket.UpdatedAt, the same field every mutator already bumps.
    // Returns the number of baskets deleted, for the caller to log.
    Task<int> DeleteStaleAsync(DateTimeOffset olderThan, CancellationToken cancellationToken);
}
