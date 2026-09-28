using System.Text.Json;
using Order.Domain;

namespace Order.Application;

public sealed class CreateOrderHandler(
    IOrderRepository orderRepository,
    IBasketClient basketClient,
    ICatalogClient catalogClient,
    IIdempotencyStore idempotencyStore,
    TimeProvider timeProvider)
{
    public async Task<CreateOrderResult> HandleAsync(
        Guid userId, string basketBearerToken, Guid idempotencyKey, CancellationToken cancellationToken = default)
    {
        // FR-ORD-04: checked first, before touching Basket/Catalog at all -
        // a replay should be cheap and side-effect-free.
        var existingOrderId = await idempotencyStore.FindOrderIdAsync(idempotencyKey, cancellationToken);
        if (existingOrderId is not null)
        {
            var existing = await orderRepository.GetByIdAsync(existingOrderId.Value, cancellationToken)
                ?? throw new InvalidOperationException(
                    $"Idempotency key {idempotencyKey} points at order {existingOrderId.Value}, which no longer exists.");
            return CreateOrderResult.Replayed(existing);
        }

        var dependencies = await LoadBasketAndCatalogAsync(basketBearerToken, cancellationToken);
        if (dependencies is null)
        {
            return CreateOrderResult.Failed(CreateOrderFailureReason.DependencyUnavailable);
        }

        var (basketLines, products) = dependencies.Value;
        if (basketLines.Count == 0)
        {
            return CreateOrderResult.Failed(CreateOrderFailureReason.BasketEmpty);
        }

        var productsById = products.ToDictionary(p => p.Id);

        var items = new List<OrderItem>();
        foreach (var line in basketLines)
        {
            // FR-BSK-05 already warns the customer about this before they
            // reach checkout - this is the backend refusing rather than
            // silently charging for fewer items than the customer saw.
            if (!productsById.TryGetValue(line.ProductId, out var product) || !product.IsVisible)
            {
                return CreateOrderResult.Failed(CreateOrderFailureReason.ItemUnavailable);
            }

            items.Add(new OrderItem(line.ProductId, product.Name, line.Quantity, Money.Create(product.Amount, product.Currency)));
        }

        var now = timeProvider.GetUtcNow();
        var order = CustomerOrder.Create(userId, items, now);
        var eventId = Guid.CreateVersion7();
        var pendingEvent = new PendingEvent(eventId, "order.created", order.Id.ToString(), BuildOrderCreatedPayload(order, eventId, now));

        await orderRepository.AddAsync(order, pendingEvent, now, cancellationToken);
        await idempotencyStore.RecordAsync(idempotencyKey, order.Id, now, cancellationToken);

        // ADR-0013: no retry/circuit breaker yet (phase 4) - if this throws,
        // the order is already durably created and its event already queued;
        // only the basket-clearing side effect is lost, a known, accepted gap.
        await basketClient.ClearBasketAsync(basketBearerToken, cancellationToken);

        return CreateOrderResult.Created(order);
    }

    // docs/04 Polly section: a dependency outage here must fail checkout
    // outright (503), not be treated as "basket empty"/"item unavailable" -
    // those mean the dependency answered but the answer fails a business
    // rule. Catalog is only queried once we know the basket isn't already
    // empty, same order as before this was extracted.
    private async Task<(IReadOnlyList<BasketLine> BasketLines, IReadOnlyList<CatalogProductSummary> Products)?> LoadBasketAndCatalogAsync(
        string basketBearerToken, CancellationToken cancellationToken)
    {
        try
        {
            var basketLines = await basketClient.GetBasketItemsAsync(basketBearerToken, cancellationToken);
            if (basketLines.Count == 0)
            {
                return (basketLines, []);
            }

            var productIds = basketLines.Select(l => l.ProductId).Distinct().ToList();
            var products = await catalogClient.GetProductsAsync(productIds, cancellationToken);
            return (basketLines, products);
        }
        catch (DependencyUnavailableException)
        {
            return null;
        }
    }

    // 06-api-and-event-conventions.md envelope. correlationId is the order's
    // own id (this is the root event of its lifecycle); causationId is null
    // (triggered by an HTTP request, not a prior message).
    private static string BuildOrderCreatedPayload(CustomerOrder order, Guid eventId, DateTimeOffset now) =>
        JsonSerializer.Serialize(new
        {
            eventId,
            eventType = "order.created",
            eventVersion = 1,
            occurredAt = now,
            producer = "order-service",
            correlationId = order.Id,
            causationId = (Guid?)null,
            data = new
            {
                orderId = order.Id,
                userId = order.UserId,
                items = order.Items.Select(i => new { productId = i.ProductId, quantity = i.Quantity }),
            },
        });
}
