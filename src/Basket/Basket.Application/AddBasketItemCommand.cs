namespace Basket.Application;

public sealed record AddBasketItemCommand(Guid ProductId, int Quantity);
