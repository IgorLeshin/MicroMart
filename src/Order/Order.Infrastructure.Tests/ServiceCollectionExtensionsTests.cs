using BuildingBlocks.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Order.Application;

namespace Order.Infrastructure.Tests;

// The wiring unit tests of the handlers cannot see: without these
// registrations KafkaConsumerService would commit reservation.* as "no
// handler" and orders would sit in Created until the deadline.
public sealed class ServiceCollectionExtensionsTests
{
    private static ServiceProvider Build() =>
        new ServiceCollection()
            .AddSingleton(TimeProvider.System)
            .AddSingleton(typeof(Microsoft.Extensions.Logging.ILogger<>), typeof(NullLogger<>))
            .AddOrderInfrastructure(
                "Host=unused;Database=unused",
                "unused:9092",
                "http://basket.unused",
                new CatalogClientOptions("http://catalog.unused", "http://keycloak.unused/token", "order", "unused"),
                SagaSettings.Default)
            .BuildServiceProvider();

    [Theory]
    [InlineData("reservation.created")]
    [InlineData("reservation.rejected")]
    [InlineData("reservation.released")]
    public void RegistersTheReservationOutcomeHandler(string eventType)
    {
        using var provider = Build();
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetKeyedService<IMessageHandler>(eventType).ShouldBeOfType<ReservationOutcomeMessageHandler>();
    }

    [Theory]
    [InlineData("payment.succeeded")]
    [InlineData("payment.failed")]
    [InlineData("payment.refunded")]
    public void RegistersThePaymentOutcomeHandler(string eventType)
    {
        using var provider = Build();
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetKeyedService<IMessageHandler>(eventType).ShouldBeOfType<PaymentOutcomeMessageHandler>();
    }

    [Fact]
    public void RegistersTheSagaDeadline()
    {
        using var provider = Build();
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<ExpireOverdueOrdersHandler>().ShouldNotBeNull();
        provider.GetServices<IHostedService>().OfType<SagaDeadlineService>().ShouldHaveSingleItem();
    }
}
