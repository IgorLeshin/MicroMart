using System.Diagnostics;
using System.Text;
using BuildingBlocks.Observability;
using Confluent.Kafka;
using NSubstitute;

namespace BuildingBlocks.Messaging.Tests;

public sealed class KafkaEventPublisherTests : IDisposable
{
    private static readonly ActivitySource Source = new(MessagingTelemetry.ActivitySourceName);
    private readonly ActivityListener listener;

    public KafkaEventPublisherTests()
    {
        // Nothing subscribes to this ActivitySource by default (same as in
        // a real service until AddMicroMartObservability's configureTracing
        // calls AddSource) - without a listener, StartActivity returns null
        // and KafkaEventPublisher would silently skip the traceparent header.
        listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == MessagingTelemetry.ActivitySourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
        };
        ActivitySource.AddActivityListener(listener);
    }

    public void Dispose() => listener.Dispose();

    [Fact]
    public async Task PublishAsync_SendsKeyAndPayloadToTheGivenTopic()
    {
        var producer = Substitute.For<IProducer<string, string>>();
        producer
            .ProduceAsync(Arg.Any<string>(), Arg.Any<Message<string, string>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new DeliveryResult<string, string>()));

        var publisher = new KafkaEventPublisher(producer);

        await publisher.PublishAsync("orders.order.v1", "order-1", "{}", CancellationToken.None);

        await producer.Received(1).ProduceAsync(
            "orders.order.v1",
            Arg.Is<Message<string, string>>(m => m.Key == "order-1" && m.Value == "{}"),
            Arg.Any<CancellationToken>());
    }

    // NFR-OBS-02: the trace must survive the broker hop, so the current span's
    // W3C traceparent has to ride along in the message headers - this is the
    // producer half of docs/06's "traceparent (...) передаётся в заголовках
    // сообщения Kafka".
    [Fact]
    public async Task PublishAsync_WithAnActiveTrace_SetsTheTraceParentHeaderToTheSpanId()
    {
        Message<string, string>? sentMessage = null;
        var producer = Substitute.For<IProducer<string, string>>();
        producer
            .ProduceAsync(Arg.Any<string>(), Arg.Do<Message<string, string>>(m => sentMessage = m), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new DeliveryResult<string, string>()));

        var publisher = new KafkaEventPublisher(producer);

        using (Source.StartActivity("test-root"))
        {
            await publisher.PublishAsync("orders.order.v1", "order-1", "{}", CancellationToken.None);
        }

        sentMessage.ShouldNotBeNull();
        sentMessage.Headers.ShouldNotBeNull();
        sentMessage.Headers.TryGetLastBytes(KafkaTraceContext.TraceParentHeaderName, out var bytes).ShouldBeTrue();
        var traceParent = Encoding.UTF8.GetString(bytes);
        traceParent.ShouldStartWith("00-");
    }
}
