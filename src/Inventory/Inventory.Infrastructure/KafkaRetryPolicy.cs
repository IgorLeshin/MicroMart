namespace Inventory.Infrastructure;

// docs/06-api-and-event-conventions.md "Доставка и потребители" (фаза 4): up
// to 5 attempts with exponential backoff, then the message is dead-lettered.
// Pure/no I/O so the attempt-count and backoff math is unit-testable without
// a broker, same reasoning as OrderCreatedEventParser being split out from
// OrderCreatedConsumerService.
public static class KafkaRetryPolicy
{
    public const int MaxAttempts = 5;

    // Fixed wait before OrderCreatedConsumerService retries publishing to the
    // dead-letter topic itself (the DLQ broker call failed, not the original
    // processing) - not exponential, this is already the last-resort path
    // and attempt counting has already reached MaxAttempts.
    public static readonly TimeSpan DeadLetterPublishRetryDelay = TimeSpan.FromSeconds(8);

    // Delay before retrying after the given attempt number failed (1-based).
    // Only meaningful for failedAttempt < MaxAttempts - the MaxAttempts-th
    // failure is dead-lettered immediately, no further delay.
    public static TimeSpan GetBackoffDelay(int failedAttempt) =>
        TimeSpan.FromSeconds(Math.Pow(2, failedAttempt - 1));
}
