using System.Globalization;
using Order.Application;
using Order.Domain;

namespace Order.Api;

internal static class OrderMappingExtensions
{
    public static OrderDto ToDto(this CustomerOrder order) =>
        new(order.Id, order.UserId, order.Status.ToString(), order.CancellationReason?.ToString(), order.Items.Select(i => i.ToDto()).ToList(), order.TotalAmount.ToDto(), order.CreatedAt);

    public static OrderItemDto ToDto(this OrderItem item) =>
        new(item.ProductId, item.ProductName, item.Quantity, item.UnitPrice.ToDto());

    public static MoneyDto ToDto(this Money money) =>
        new(money.Amount.ToString("F2", CultureInfo.InvariantCulture), money.Currency);

    public static OrderSagaDto ToDto(this OrderSaga saga) =>
        new(saga.OrderId, saga.State.ToString(), saga.ReleasePending, saga.RefundPending, saga.CreatedAt, saga.UpdatedAt);

    public static OrderPageDto ToDto(this OrderPage page) =>
        new(page.Items.Select(o => o.ToDto()).ToList(), page.Page, page.PageSize, page.Total);
}
