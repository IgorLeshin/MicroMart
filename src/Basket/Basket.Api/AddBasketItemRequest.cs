namespace Basket.Api;

public sealed record AddBasketItemRequest(Guid ProductId, int Quantity);
