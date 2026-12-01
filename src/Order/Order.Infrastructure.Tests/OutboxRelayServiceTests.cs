using BuildingBlocks.Messaging;
using Order.Application;
using Order.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Order.Infrastructure.Tests;

public sealed class OutboxRelayServiceTests : PostgresIntegrationTestBase
{
    private static readonly DateTimeOffset Now = new(2026, 9, 26, 12, 0, 0, TimeSpan.Zero);

    private static OrderItem MakeItem() =>
        new(Guid.CreateVersion7(), "Widget", 1, Money.Create(10m, "EUR"));

    [Fact]
    public async Task RunOnceAsync_PublishesPendingMessagesAndMarksThemProcessed()
    {
        var order = CustomerOrder.Create(Guid.CreateVersion7(), [MakeItem()], Now);
        var pendingEvent = new PendingEvent(Guid.CreateVersion7(), "reserve-stock", order.Id.ToString(), "{}");

        await using var context = CreateContext();
        await new OrderRepository(context).AddAsync(order, OrderSaga.Start(order.Id, Now).Saga, [pendingEvent], Guid.CreateVersion7(), Now, CancellationToken.None);

        var publisher = Substitute.For<IEventPublisher>();
        var service = CreateService(publisher);

        await service.RunOnceAsync(CancellationToken.None);

        await publisher.Received(1).PublishAsync("inventory.commands.v1", order.Id.ToString(), "{}", Arg.Any<CancellationToken>());
        (await GetProcessedAtAsync(pendingEvent.Id)).ShouldBe(Now);
    }

    [Fact]
    public async Task RunOnceAsync_WithNoPendingMessages_DoesNotCallThePublisher()
    {
        var publisher = Substitute.For<IEventPublisher>();
        var service = CreateService(publisher);

        await service.RunOnceAsync(CancellationToken.None);

        await publisher.DidNotReceiveWithAnyArgs().PublishAsync(default!, default!, default!, default);
    }

    [Fact]
    public async Task RunOnceAsync_WithAnAlreadyProcessedMessage_DoesNotPublishItAgain()
    {
        var order = CustomerOrder.Create(Guid.CreateVersion7(), [MakeItem()], Now);
        var pendingEvent = new PendingEvent(Guid.CreateVersion7(), "reserve-stock", order.Id.ToString(), "{}");

        await using var context = CreateContext();
        await new OrderRepository(context).AddAsync(order, OrderSaga.Start(order.Id, Now).Saga, [pendingEvent], Guid.CreateVersion7(), Now, CancellationToken.None);

        var firstPublisher = Substitute.For<IEventPublisher>();
        await CreateService(firstPublisher).RunOnceAsync(CancellationToken.None);

        var secondPublisher = Substitute.For<IEventPublisher>();
        await CreateService(secondPublisher).RunOnceAsync(CancellationToken.None);

        await secondPublisher.DidNotReceiveWithAnyArgs().PublishAsync(default!, default!, default!, default);
    }

    // Unknown message types (a future event type published before this
    // relay's Topics map is updated for it) must not crash the whole pass -
    // every other pending message still gets relayed.
    [Fact]
    public async Task RunOnceAsync_WithAnUnknownMessageType_SkipsItButStillPublishesOthers()
    {
        var knownOrder = CustomerOrder.Create(Guid.CreateVersion7(), [MakeItem()], Now);
        var knownEvent = new PendingEvent(Guid.CreateVersion7(), "reserve-stock", knownOrder.Id.ToString(), "{}");
        var unknownOrder = CustomerOrder.Create(Guid.CreateVersion7(), [MakeItem()], Now);
        var unknownEvent = new PendingEvent(Guid.CreateVersion7(), "order.something_else", unknownOrder.Id.ToString(), "{}");

        await using var context = CreateContext();
        var repository = new OrderRepository(context);
        await repository.AddAsync(unknownOrder, OrderSaga.Start(unknownOrder.Id, Now).Saga, [unknownEvent], Guid.CreateVersion7(), Now, CancellationToken.None);
        await repository.AddAsync(knownOrder, OrderSaga.Start(knownOrder.Id, Now).Saga, [knownEvent], Guid.CreateVersion7(), Now, CancellationToken.None);

        var publisher = Substitute.For<IEventPublisher>();
        await CreateService(publisher).RunOnceAsync(CancellationToken.None);

        await publisher.Received(1).PublishAsync("inventory.commands.v1", knownOrder.Id.ToString(), "{}", Arg.Any<CancellationToken>());
        (await GetProcessedAtAsync(unknownEvent.Id)).ShouldBeNull();
    }

    // NFR-ARC-03: a Kafka outage during a pass must not lose the event - the
    // message stays unprocessed (no partial ProcessedAt) and is retried,
    // successfully, on the next poll once the broker is back.
    [Fact]
    public async Task RunOnceAsync_WhenPublisherFails_LeavesMessageUnprocessedForRetry()
    {
        var order = CustomerOrder.Create(Guid.CreateVersion7(), [MakeItem()], Now);
        var pendingEvent = new PendingEvent(Guid.CreateVersion7(), "reserve-stock", order.Id.ToString(), "{}");

        await using var context = CreateContext();
        await new OrderRepository(context).AddAsync(order, OrderSaga.Start(order.Id, Now).Saga, [pendingEvent], Guid.CreateVersion7(), Now, CancellationToken.None);

        var brokenPublisher = Substitute.For<IEventPublisher>();
        brokenPublisher
            .PublishAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException(new InvalidOperationException("broker unavailable")));

        await CreateService(brokenPublisher).RunOnceAsync(CancellationToken.None);

        (await GetProcessedAtAsync(pendingEvent.Id)).ShouldBeNull();

        var recoveredPublisher = Substitute.For<IEventPublisher>();
        await CreateService(recoveredPublisher).RunOnceAsync(CancellationToken.None);

        await recoveredPublisher.Received(1)
            .PublishAsync("inventory.commands.v1", order.Id.ToString(), "{}", Arg.Any<CancellationToken>());
        (await GetProcessedAtAsync(pendingEvent.Id)).ShouldBe(Now);
    }

    private async Task<DateTimeOffset?> GetProcessedAtAsync(Guid outboxMessageId)
    {
        // A scalar SqlQuery<T> (no property names to convention-translate)
        // needs its column aliased to exactly "Value" - EF's own generated
        // wrapper references it by that literal name (Basket.Infrastructure.Tests
        // has the same "AS \"Value\"" pattern for its SqlQuery<int> count).
        await using var context = CreateContext();
        return await context.Database
            .SqlQuery<DateTimeOffset?>($"SELECT processed_at AS \"Value\" FROM outbox_messages WHERE id = {outboxMessageId}")
            .SingleAsync();
    }

    private OutboxRelayService<OrderDbContext> CreateService(IEventPublisher publisher)
    {
        var services = new ServiceCollection();
        services.AddDbContext<OrderDbContext>(options =>
            options.UseNpgsql(ConnectionString).UseSnakeCaseNamingConvention());
        var provider = services.BuildServiceProvider();

        return new OutboxRelayService<OrderDbContext>(
            provider.GetRequiredService<IServiceScopeFactory>(),
            publisher,
            new FixedTimeProvider(Now),
            new OutboxRelayOptions(TimeSpan.FromSeconds(2), OrderMessageTopics.ByType),
            NullLogger<OutboxRelayService<OrderDbContext>>.Instance);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
