namespace Inventory.Infrastructure.Tests;

public sealed class KafkaRetryPolicyTests
{
    [Fact]
    public void MaxAttempts_IsFive()
    {
        KafkaRetryPolicy.MaxAttempts.ShouldBe(5);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 4)]
    [InlineData(4, 8)]
    public void GetBackoffDelay_DoublesWithEachFailedAttempt(int failedAttempt, int expectedSeconds)
    {
        KafkaRetryPolicy.GetBackoffDelay(failedAttempt).ShouldBe(TimeSpan.FromSeconds(expectedSeconds));
    }
}
