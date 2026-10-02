namespace BuildingBlocks.Messaging.Tests;

// docs/06 "Доставка и потребители": 5 attempts, 1s/2s/4s/8s between them.
public sealed class KafkaRetryPolicyTests
{
    [Fact]
    public void Default_MaxAttempts_IsFive()
    {
        KafkaRetryPolicy.Default.MaxAttempts.ShouldBe(5);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 4)]
    [InlineData(4, 8)]
    public void Default_BackoffDelay_DoublesWithEachFailedAttempt(int failedAttempt, int expectedSeconds)
    {
        KafkaRetryPolicy.Default.BackoffDelay(failedAttempt).ShouldBe(TimeSpan.FromSeconds(expectedSeconds));
    }
}
