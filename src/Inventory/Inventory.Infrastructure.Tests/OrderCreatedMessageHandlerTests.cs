using BuildingBlocks.Messaging;
using Inventory.Application;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Inventory.Infrastructure.Tests;

// The seam between BuildingBlocks.Messaging and Inventory: an order.created
// delivered by KafkaConsumerService reaches the stock repository with the
// event's own eventId (the dedupe key, NFR-ARC-04) and every item.
public sealed class OrderCreatedMessageHandlerTests
{
    [Fact]
    public async Task HandleAsync_AppliesTheOrderCreatedPayloadUnderItsEventId()
    {
        var repository = Substitute.For<IStockRepository>();
        repository
            .ApplyOrderCreatedAsync(default, default!, default, default)
            .ReturnsForAnyArgs(new ApplyOrderCreatedResult(WasDuplicate: false, Items: []));
        var handler = new OrderCreatedMessageHandler(
            new ApplyOrderCreatedHandler(repository, TimeProvider.System),
            NullLogger<OrderCreatedMessageHandler>.Instance);
        var message = new ConsumedEvent(
            Guid.Parse("0192f0c8-0000-7000-8000-000000000001"),
            OrderCreatedMessageHandler.EventType,
            "orders.order.v1",
            "0192f0c8-0000-7000-8000-000000000002",
            OrderCreatedEventParserTests.Payload);

        await handler.HandleAsync(message, CancellationToken.None);

        await repository.Received(1).ApplyOrderCreatedAsync(
            Guid.Parse("0192f0c8-0000-7000-8000-000000000001"),
            Arg.Is<IReadOnlyList<OrderCreatedItem>>(items =>
                items.Count == 2 &&
                items[0].ProductId == Guid.Parse("0192f0c8-0000-7000-8000-000000000004") &&
                items[0].Quantity == 2),
            Arg.Any<DateTimeOffset>(),
            Arg.Any<CancellationToken>());
    }
}
