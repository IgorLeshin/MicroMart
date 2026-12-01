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
        if (await FindReplayAsync(userId, idempotencyKey, cancellationToken) is { } replayed)
        {
            return replayed;
        }

        var dependencies = await LoadBasketAndCatalogAsync(basketBearerToken, cancellationToken);
        if (dependencies is null)
        {
            return CreateOrderResult.Failed(CreateOrderFailureReason.DependencyUnavailable);
        }

        var (basketLines, products) = dependencies.Value;
        if (basketLines.Count == 0)
        {
            // Looked up again: a concurrent request with the same key may
            // have placed the order and emptied the basket since the check
            // above - "basket empty" would then hide an order that exists.
            return await FindReplayAsync(userId, idempotencyKey, cancellationToken)
                ?? CreateOrderResult.Failed(CreateOrderFailureReason.BasketEmpty);
        }

        var items = SnapshotItems(basketLines, products);
        if (items is null)
        {
            return CreateOrderResult.Failed(CreateOrderFailureReason.ItemUnavailable);
        }

        var now = timeProvider.GetUtcNow();
        var order = CustomerOrder.Create(userId, items, now);

        // docs/07 "Orchestration": the saga starts with the order, and its
        // first command (reserve-stock) commits with both. No message caused
        // it - an HTTP request did - so causationId is null.
        var (saga, commands) = OrderSaga.Start(order.Id, now);
        var messages = commands.Select(c => OrderCommands.Build(c, order, causationId: null, now)).ToList();

        if (!await orderRepository.AddAsync(order, saga, messages, idempotencyKey, now, cancellationToken))
        {
            return await FindReplayAsync(userId, idempotencyKey, cancellationToken)
                ?? throw new InvalidOperationException(
                    $"Idempotency key {idempotencyKey} was reported as taken, but no order is stored under it.");
        }

        // ADR-0013: no retry/circuit breaker yet (phase 4) - if this throws,
        // the order is already durably created and its first command already queued;
        // only the basket-clearing side effect is lost, a known, accepted gap.
        await basketClient.ClearBasketAsync(basketBearerToken, cancellationToken);

        return CreateOrderResult.Created(order);
    }

    private async Task<CreateOrderResult?> FindReplayAsync(Guid userId, Guid idempotencyKey, CancellationToken cancellationToken)
    {
        var orderId = await idempotencyStore.FindOrderIdAsync(userId, idempotencyKey, cancellationToken);
        if (orderId is null)
        {
            return null;
        }

        var existing = await orderRepository.GetByIdAsync(orderId.Value, cancellationToken)
            ?? throw new InvalidOperationException(
                $"Idempotency key {idempotencyKey} points at order {orderId.Value}, which no longer exists.");
        return CreateOrderResult.Replayed(existing);
    }

    // Null when a product is gone or hidden. FR-BSK-05 already warns the
    // customer about this before they reach checkout - this is the backend
    // refusing rather than silently charging for fewer items than the
    // customer saw.
    private static List<OrderItem>? SnapshotItems(IReadOnlyList<BasketLine> basketLines, IReadOnlyList<CatalogProductSummary> products)
    {
        var productsById = products.ToDictionary(p => p.Id);

        var items = new List<OrderItem>();
        foreach (var line in basketLines)
        {
            if (!productsById.TryGetValue(line.ProductId, out var product) || !product.IsVisible)
            {
                return null;
            }

            items.Add(new OrderItem(line.ProductId, product.Name, line.Quantity, Money.Create(product.Amount, product.Currency)));
        }

        return items;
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
}
