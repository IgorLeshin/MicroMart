using Microsoft.Extensions.DependencyInjection;

namespace BuildingBlocks.Messaging.Tests;

// KafkaConsumerServiceTests register a handler instance by hand; this pins
// the real registration path - keyed by eventType, a fresh instance per
// scope (a handler may hold a scoped DbContext), nothing for other types.
public sealed class MessagingServiceCollectionExtensionsTests
{
    [Fact]
    public void AddMessageHandler_ResolvesByEventTypeWithAFreshInstancePerScope()
    {
        var provider = new ServiceCollection()
            .AddMessageHandler<NoOpHandler>("order.created")
            .BuildServiceProvider();

        using var first = provider.CreateScope();
        using var second = provider.CreateScope();
        var a = first.ServiceProvider.GetKeyedService<IMessageHandler>("order.created");
        var b = second.ServiceProvider.GetKeyedService<IMessageHandler>("order.created");

        a.ShouldBeOfType<NoOpHandler>();
        b.ShouldNotBeNull();
        b.ShouldNotBeSameAs(a);
        first.ServiceProvider.GetKeyedService<IMessageHandler>("order.confirmed").ShouldBeNull();
    }

    private sealed class NoOpHandler : IMessageHandler
    {
        public Task HandleAsync(ConsumedEvent message, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
