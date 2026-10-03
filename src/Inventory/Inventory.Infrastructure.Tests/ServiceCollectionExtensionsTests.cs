using BuildingBlocks.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Inventory.Infrastructure.Tests;

// The wiring a unit test of the handler alone cannot see: without this
// registration KafkaConsumerService would commit reserve-stock/cancelled as
// "no handler" and stock would silently stop changing. Resolving builds the
// DbContext but never opens a connection, so no database is needed.
public sealed class ServiceCollectionExtensionsTests
{
    [Theory]
    [InlineData("reserve-stock", typeof(ReserveStockMessageHandler))]
    [InlineData("release-reservation", typeof(ReleaseReservationMessageHandler))]
    public void AddInventoryInfrastructure_RegistersAHandlerPerConsumedEventType(string eventType, Type handlerType)
    {
        var provider = new ServiceCollection()
            .AddSingleton(TimeProvider.System)
            .AddSingleton(typeof(Microsoft.Extensions.Logging.ILogger<>), typeof(NullLogger<>))
            .AddInventoryInfrastructure("Host=unused;Database=unused", "unused:9092")
            .BuildServiceProvider();

        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetKeyedService<IMessageHandler>(eventType).ShouldNotBeNull().GetType().ShouldBe(handlerType);
    }
}
