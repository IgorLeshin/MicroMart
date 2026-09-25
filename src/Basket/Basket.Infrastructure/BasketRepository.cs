using Basket.Application;
using Basket.Domain;
using Microsoft.EntityFrameworkCore;

namespace Basket.Infrastructure;

public sealed class BasketRepository(BasketDbContext context) : IBasketRepository
{
    // Tracked, not AsNoTracking - handlers mutate the loaded instance in
    // place and call SaveAsync afterwards in the same request (same reason
    // as Catalog's ProductRepository.SetVisibilityAsync). Items is an owned
    // collection, so EF Core loads it automatically with the owner - no
    // explicit Include needed. This class has no cache, so both interface
    // reads are the same query - CachedBasketRepository is what actually
    // makes GetByUserIdAsync cache-aside and GetTrackedByUserIdAsync a
    // guaranteed-fresh, always-tracked passthrough.
    public Task<CustomerBasket?> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken) =>
        GetTrackedByUserIdAsync(userId, cancellationToken);

    public Task<CustomerBasket?> GetTrackedByUserIdAsync(Guid userId, CancellationToken cancellationToken) =>
        context.Baskets.SingleOrDefaultAsync(b => b.UserId == userId, cancellationToken);

    public async Task<bool> AddAsync(CustomerBasket basket, CancellationToken cancellationToken)
    {
        context.Baskets.Add(basket);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException)
        {
            // Unique index on user_id (CustomerBasketConfiguration) rejected
            // a concurrent insert for the same user. Detach, not just catch:
            // SaveChangesAsync leaves the failed entity tracked in Added
            // state, and this context is reused for the caller's fallback
            // GetTrackedByUserIdAsync/SaveAsync - an undetached entity would
            // fail the exact same unique constraint on the next SaveChangesAsync.
            context.Entry(basket).State = EntityState.Detached;
            return false;
        }
    }

    // basket is already tracked (retrieved via GetTrackedByUserIdAsync
    // earlier in the same handler call) - nothing left to do but flush the
    // change tracker. The parameter stays in the signature for symmetry
    // with AddAsync and so callers state which aggregate they mean to persist.
    public Task SaveAsync(CustomerBasket basket, CancellationToken cancellationToken) =>
        context.SaveChangesAsync(cancellationToken);

    // One atomic SQL statement, not load-then-RemoveRange: the latter
    // deletes by primary key alone, never re-checking updated_at at delete
    // time, so a basket that was stale when SELECTed but got a fresh
    // update from its owner before the DELETE commits would still be wiped
    // out - a real TOCTOU data-loss bug (security-reviewer, PR-0038). A
    // single `DELETE ... WHERE updated_at < @cutoff` doesn't have this gap:
    // Postgres evaluates the predicate as part of the same statement under
    // MVCC, and if a concurrent UPDATE is touching the same row, this
    // statement waits for it and re-checks the (now current) row afterwards
    // rather than deleting blind - standard Postgres UPDATE/DELETE
    // concurrency behavior, not something this code has to implement
    // itself. Cascades to basket_items via the FK's ON DELETE CASCADE
    // (InitialCreate migration), not EF Core's change-tracker cascade,
    // since no entities are loaded/tracked here - confirmed by the
    // integration test asserting basket_items ends up empty too.
    public Task<int> DeleteStaleAsync(DateTimeOffset olderThan, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM baskets WHERE updated_at < {olderThan}", cancellationToken);
}
