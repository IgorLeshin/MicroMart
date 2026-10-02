namespace BuildingBlocks.Messaging;

// docs/06 "Доставка и потребители" (phase 4): up to MaxAttempts attempts
// with exponential backoff 1s/2s/4s/8s, then the message is dead-lettered.
// An instance rather than static constants (as it was in Inventory until
// phase 6) only so tests can run KafkaConsumerService without real waits -
// Default is what every service uses.
public sealed record KafkaRetryPolicy(
    int MaxAttempts,
    Func<int, TimeSpan> BackoffDelay,
    TimeSpan DeadLetterPublishRetryDelay)
{
    // BackoffDelay takes the 1-based number of the attempt that just failed;
    // only meaningful below MaxAttempts - the MaxAttempts-th failure is
    // dead-lettered immediately. DeadLetterPublishRetryDelay is a fixed wait
    // before retrying the DLQ publish itself (last-resort path, not
    // exponential).
    public static KafkaRetryPolicy Default { get; } = new(
        MaxAttempts: 5,
        BackoffDelay: failedAttempt => TimeSpan.FromSeconds(Math.Pow(2, failedAttempt - 1)),
        DeadLetterPublishRetryDelay: TimeSpan.FromSeconds(8));
}
