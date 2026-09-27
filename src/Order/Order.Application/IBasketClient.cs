namespace Order.Application;

// Port over Basket's getBasket/clearBasket (ADR-0014: the caller's own JWT is
// propagated - this is an on-behalf-of-the-user call, unlike ICatalogClient
// below). Order only reads the bare productId/quantity lines to build its
// own priced snapshot (ADR-0013); it deliberately ignores Basket's own
// Catalog-enriched view and does its own independent Catalog lookup instead.
public interface IBasketClient
{
    Task<IReadOnlyList<BasketLine>> GetBasketItemsAsync(string bearerToken, CancellationToken cancellationToken);

    // Called once, right after the order is durably created (FR-BSK-04) -
    // never on an idempotent replay, which must not touch whatever the
    // customer's basket holds now.
    Task ClearBasketAsync(string bearerToken, CancellationToken cancellationToken);
}

public sealed record BasketLine(Guid ProductId, int Quantity);
