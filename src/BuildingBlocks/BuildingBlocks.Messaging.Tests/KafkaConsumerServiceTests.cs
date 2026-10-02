using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace BuildingBlocks.Messaging.Tests;

// The consume loop (dispatch, retry, seek, DLQ, commit) against a scripted
// broker (FakeConsumer). Until phase 6 this loop lived in Inventory's
// OrderCreatedConsumerService with no unit tests at all.
public sealed class KafkaConsumerServiceTests
{
    private const string Topic = "orders.order.v1";

    private static readonly KafkaRetryPolicy NoWaitPolicy = new(
        MaxAttempts: 3, BackoffDelay: _ => TimeSpan.Zero, DeadLetterPublishRetryDelay: TimeSpan.Zero);

    private readonly IMessageHandler handler = Substitute.For<IMessageHandler>();
    private readonly IDeadLetterPublisher deadLetters = Substitute.For<IDeadLetterPublisher>();

    private static string Envelope(string eventType, Guid eventId) =>
        $$$"""{"eventId":"{{{eventId}}}","eventType":"{{{eventType}}}","data":{}}""";

    [Fact]
    public async Task HandledEventType_IsDispatchedToItsHandlerAndCommitted()
    {
        var eventId = Guid.CreateVersion7();
        var consumer = new FakeConsumer(Topic, ("order-1", Envelope("order.created", eventId)));

        await RunAsync(consumer);

        await handler.Received(1).HandleAsync(
            Arg.Is<ConsumedEvent>(e => e.EventId == eventId && e.EventType == "order.created" && e.Topic == Topic && e.Key == "order-1"),
            Arg.Any<CancellationToken>());
        consumer.CommittedOffsets.ShouldBe([0]);
    }

    // docs/06 "Диспетчеризация по eventType": a type this service has no
    // handler for is normal (several types share a topic) - committed with
    // no action and no DLQ, never treated as a failure.
    [Fact]
    public async Task UnhandledEventType_IsCommittedWithoutCallingAnyHandler()
    {
        var consumer = new FakeConsumer(Topic, ("order-1", Envelope("order.confirmed", Guid.CreateVersion7())));

        await RunAsync(consumer);

        await handler.DidNotReceiveWithAnyArgs().HandleAsync(default!, default);
        await deadLetters.DidNotReceiveWithAnyArgs().PublishAsync(default!, default!, default!, default!, default);
        consumer.CommittedOffsets.ShouldBe([0]);
    }

    [Fact]
    public async Task TransientHandlerFailure_IsRetriedFromTheSameOffsetAndThenCommitted()
    {
        handler.HandleAsync(Arg.Any<ConsumedEvent>(), Arg.Any<CancellationToken>())
            .Returns(_ => throw new InvalidOperationException("db blip"), _ => Task.CompletedTask);
        var consumer = new FakeConsumer(Topic, ("order-1", Envelope("order.created", Guid.CreateVersion7())));

        await RunAsync(consumer);

        await handler.ReceivedWithAnyArgs(2).HandleAsync(default!, default);
        consumer.SeekedOffsets.ShouldBe([0]);
        consumer.CommittedOffsets.ShouldBe([0]);
        await deadLetters.DidNotReceiveWithAnyArgs().PublishAsync(default!, default!, default!, default!, default);
    }

    [Fact]
    public async Task PersistentHandlerFailure_IsDeadLetteredAfterMaxAttemptsAndCommitted()
    {
        handler.HandleAsync(Arg.Any<ConsumedEvent>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("always broken"));
        var payload = Envelope("order.created", Guid.CreateVersion7());
        var consumer = new FakeConsumer(Topic, ("order-1", payload));

        await RunAsync(consumer);

        await handler.ReceivedWithAnyArgs(NoWaitPolicy.MaxAttempts).HandleAsync(default!, default);
        await deadLetters.Received(1).PublishAsync(
            "orders.order.v1.dlq",
            "order-1",
            payload,
            Arg.Is<IReadOnlyDictionary<string, string>>(h =>
                h[DeadLetterHeaders.OriginalTopicKey] == Topic &&
                h[DeadLetterHeaders.AttemptsKey] == "3" &&
                h[DeadLetterHeaders.FailureReasonKey] == nameof(InvalidOperationException)),
            Arg.Any<CancellationToken>());
        consumer.CommittedOffsets.ShouldBe([0]);
    }

    // Not an envelope at all - poison, not "unknown type": it must reach the
    // DLQ for a human to look at, not be committed silently.
    [Fact]
    public async Task MalformedPayload_IsDeadLetteredWithoutCallingAnyHandler()
    {
        var consumer = new FakeConsumer(Topic, ("order-1", "not json"));

        await RunAsync(consumer);

        await handler.DidNotReceiveWithAnyArgs().HandleAsync(default!, default);
        await deadLetters.ReceivedWithAnyArgs(1).PublishAsync(default!, default!, default!, default!, default);
        consumer.CommittedOffsets.ShouldBe([0]);
    }

    // PR-0064 regression: a failed offset commit after a successful handler
    // must not count as a processing attempt - otherwise a message that WAS
    // applied could eventually be dead-lettered.
    [Fact]
    public async Task CommitFailureAfterSuccess_IsRedeliveredButNeverDeadLettered()
    {
        var consumer = new FakeConsumer(Topic, ("order-1", Envelope("order.created", Guid.CreateVersion7())))
        {
            FailingCommits = NoWaitPolicy.MaxAttempts,
        };

        await RunAsync(consumer);

        await handler.ReceivedWithAnyArgs(NoWaitPolicy.MaxAttempts + 1).HandleAsync(default!, default);
        await deadLetters.DidNotReceiveWithAnyArgs().PublishAsync(default!, default!, default!, default!, default);
        consumer.CommittedOffsets.ShouldBe([0]);
    }

    [Fact]
    public async Task DeadLetterPublishFailure_LeavesTheOffsetUncommittedUntilTheDlqAcceptsIt()
    {
        handler.HandleAsync(Arg.Any<ConsumedEvent>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("always broken"));
        deadLetters.PublishAsync(default!, default!, default!, default!, default).ReturnsForAnyArgs(
            _ => throw new KafkaException(ErrorCode.Local_Transport),
            _ => Task.CompletedTask);
        var consumer = new FakeConsumer(Topic, ("order-1", Envelope("order.created", Guid.CreateVersion7())));

        await RunAsync(consumer);

        await deadLetters.ReceivedWithAnyArgs(2).PublishAsync(default!, default!, default!, default!, default);
        consumer.CommittedOffsets.ShouldBe([0]);
    }

    [Fact]
    public async Task SubscribesToEveryConfiguredTopic()
    {
        var consumer = new FakeConsumer(Topic);

        await RunAsync(consumer, topics: ["inventory.reservation.v1", "payments.payment.v1"]);

        consumer.SubscribedTopics.ShouldBe(["inventory.reservation.v1", "payments.payment.v1"]);
    }

    private async Task RunAsync(FakeConsumer consumer, IReadOnlyList<string>? topics = null)
    {
        var services = new ServiceCollection();
        services.AddKeyedScoped<IMessageHandler>("order.created", (_, _) => handler);
        var provider = services.BuildServiceProvider();

        var service = new KafkaConsumerService(
            consumer.Client,
            provider.GetRequiredService<IServiceScopeFactory>(),
            deadLetters,
            new KafkaConsumerOptions(topics ?? [Topic], NoWaitPolicy),
            NullLogger<KafkaConsumerService>.Instance);

        await service.StartAsync(CancellationToken.None);
        await service.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(10));
    }
}
