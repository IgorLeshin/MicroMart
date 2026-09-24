namespace Basket.Api;

public sealed record BasketDto(Guid Id, Guid UserId, IReadOnlyList<BasketItemDto> Items, DateTimeOffset UpdatedAt);
