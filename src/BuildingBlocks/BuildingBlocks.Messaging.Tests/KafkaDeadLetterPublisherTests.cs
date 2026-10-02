using System.Text;
using Confluent.Kafka;
using NSubstitute;

namespace BuildingBlocks.Messaging.Tests;

public sealed class KafkaDeadLetterPublisherTests
{
    [Fact]
    public async Task PublishAsync_SendsKeyPayloadAndHeadersToTheGivenTopic()
    {
        var producer = Substitute.For<IProducer<string, string>>();
        producer
            .ProduceAsync(Arg.Any<string>(), Arg.Any<Message<string, string>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new DeliveryResult<string, string>()));

        var publisher = new KafkaDeadLetterPublisher(producer);
        var headers = new Dictionary<string, string> { ["x-attempts"] = "5", ["x-original-topic"] = "orders.order.v1" };
        var expectedAttemptsBytes = Encoding.UTF8.GetBytes("5");

        await publisher.PublishAsync("orders.order.v1.dlq", "order-1", "{}", headers, CancellationToken.None);

        await producer.Received(1).ProduceAsync(
            "orders.order.v1.dlq",
            Arg.Is<Message<string, string>>(m =>
                m.Key == "order-1" &&
                m.Value == "{}" &&
                m.Headers!.Count == 2 &&
                m.Headers.GetLastBytes("x-attempts").SequenceEqual(expectedAttemptsBytes)),
            Arg.Any<CancellationToken>());
    }
}
