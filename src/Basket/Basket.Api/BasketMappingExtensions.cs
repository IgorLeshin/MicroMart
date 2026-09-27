using System.Globalization;
using Basket.Domain;
using Basket.Infrastructure;

namespace Basket.Api;

internal static class BasketMappingExtensions
{
    // FR-BSK-03/05: Basket stores only productId/quantity (ADR-0013) - every
    // response enriches items with a live Catalog lookup instead of a stored
    // copy, so the caller always sees the current name/price/availability.
    public static async Task<BasketDto> ToEnrichedDtoAsync(
        this CustomerBasket basket, ICatalogClient catalogClient, CancellationToken cancellationToken)
    {
        var productIds = basket.Items.Select(i => i.ProductId).Distinct().ToList();
        var summaries = await catalogClient.GetProductsAsync(productIds, cancellationToken);
        var byId = summaries.ToDictionary(s => s.Id);

        var items = basket.Items.Select(item => byId.TryGetValue(item.ProductId, out var summary)
            ? new BasketItemDto(
                item.ProductId,
                item.Quantity,
                summary.Name,
                new MoneyDto(summary.Amount.ToString("F2", CultureInfo.InvariantCulture), summary.Currency),
                summary.IsVisible)
            // Not in Catalog's response at all - hidden or the id no longer
            // resolves to anything (ADR-0013's accepted dangling-reference
            // compromise). Either way, "not available" (FR-BSK-05).
            : new BasketItemDto(item.ProductId, item.Quantity, ProductName: null, UnitPrice: null, IsAvailable: false))
            .ToList();

        return new BasketDto(basket.Id, basket.UserId, items, basket.UpdatedAt);
    }
}
