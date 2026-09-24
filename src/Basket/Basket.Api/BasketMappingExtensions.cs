using Basket.Domain;

namespace Basket.Api;

internal static class BasketMappingExtensions
{
    public static BasketDto ToDto(this CustomerBasket basket) =>
        new(basket.Id, basket.UserId, basket.Items.Select(i => i.ToDto()).ToList(), basket.UpdatedAt);

    public static BasketItemDto ToDto(this BasketItem item) =>
        new(item.ProductId, item.Quantity);
}
