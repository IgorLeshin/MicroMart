using BuildingBlocks.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Payment.Application;
using Payment.Infrastructure.Provider;

namespace Payment.Infrastructure.Tests;

// The wiring a unit test of the handler alone cannot see: without these
// registrations KafkaConsumerService would commit order.confirmed/cancelled
// as "no handler" and nothing would ever be charged. Resolving builds the
// DbContext but never opens a connection, so no database is needed.
public sealed class ServiceCollectionExtensionsTests
{
    private static ServiceProvider BuildProvider()
    {
        FakeProviderSettings.TryCreate("Succeed", 0.5, out var settings).ShouldBeTrue();
        return new ServiceCollection()
            .AddSingleton(TimeProvider.System)
            .AddSingleton<ILoggerFactory, NullLoggerFactory>()
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddPaymentInfrastructure("Host=unused;Database=unused", "unused:9092", settings!, PaymentProviderResilienceOptions.Default)
            .BuildServiceProvider();
    }

    [Theory]
    [InlineData("order.confirmed", typeof(OrderConfirmedMessageHandler))]
    [InlineData("order.cancelled", typeof(OrderCancelledMessageHandler))]
    public void AddPaymentInfrastructure_RegistersAHandlerPerConsumedEventType(string eventType, Type handlerType)
    {
        using var provider = BuildProvider();
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetKeyedService<IMessageHandler>(eventType).ShouldNotBeNull().GetType().ShouldBe(handlerType);
    }

    [Fact]
    public void AddPaymentInfrastructure_PutsTheFakeProviderBehindPolly()
    {
        using var provider = BuildProvider();

        provider.GetRequiredService<IPaymentProvider>().ShouldBeOfType<ResilientPaymentProvider>();
        provider.GetRequiredService<IPaymentProviderClient>().ShouldBeOfType<FakePaymentProviderClient>();
    }
}
