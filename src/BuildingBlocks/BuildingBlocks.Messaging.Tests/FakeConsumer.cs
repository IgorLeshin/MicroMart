using Confluent.Kafka;
using NSubstitute;

namespace BuildingBlocks.Messaging.Tests;

// Scripted IConsumer for KafkaConsumerService: Consume walks a fixed list of
// messages (offsets 0..n-1 on partition 0), Seek moves the read position
// back exactly like the real client, and once the list is exhausted Consume
// throws OperationCanceledException - what the real client does when the
// host's stopping token fires - so the loop ends on its own.
internal sealed class FakeConsumer
{
    private readonly List<ConsumeResult<string, string>> messages;
    private int position;
    private int commitCalls;

    public FakeConsumer(string topic, params (string Key, string Value)[] script)
    {
        messages = script
            .Select((m, i) => new ConsumeResult<string, string>
            {
                TopicPartitionOffset = new TopicPartitionOffset(topic, new Partition(0), new Offset(i)),
                Message = new Message<string, string> { Key = m.Key, Value = m.Value, Headers = [] },
            })
            .ToList();

        Client = Substitute.For<IConsumer<string, string>>();
        Client.Consume(Arg.Any<CancellationToken>()).Returns(_ => Next());
        Client.When(c => c.Seek(Arg.Any<TopicPartitionOffset>()))
            .Do(call => OnSeek(call.Arg<TopicPartitionOffset>()));
        Client.When(c => c.Commit(Arg.Any<ConsumeResult<string, string>>()))
            .Do(call => OnCommit(call.Arg<ConsumeResult<string, string>>()));
        Client.When(c => c.Subscribe(Arg.Any<IEnumerable<string>>()))
            .Do(call => SubscribedTopics = call.Arg<IEnumerable<string>>().ToList());
    }

    public IConsumer<string, string> Client { get; }

    // How many Commit calls fail (KafkaException) before commits succeed.
    public int FailingCommits { get; init; }

    public List<long> CommittedOffsets { get; } = [];

    public List<long> SeekedOffsets { get; } = [];

    public IReadOnlyList<string> SubscribedTopics { get; private set; } = [];

    private ConsumeResult<string, string> Next()
    {
        if (position >= messages.Count)
        {
            throw new OperationCanceledException();
        }

        return messages[position++];
    }

    private void OnSeek(TopicPartitionOffset offset)
    {
        SeekedOffsets.Add(offset.Offset.Value);
        position = (int)offset.Offset.Value;
    }

    private void OnCommit(ConsumeResult<string, string> result)
    {
        if (commitCalls++ < FailingCommits)
        {
            throw new KafkaException(ErrorCode.Local_Transport);
        }

        CommittedOffsets.Add(result.Offset.Value);
    }
}
