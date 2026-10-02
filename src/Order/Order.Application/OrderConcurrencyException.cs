namespace Order.Application;

// The order row changed between read and write (xmin, docs/07): a consumer,
// the saga deadline and an HTTP call can transition the same order at once.
// OrderTransitionRunner re-reads and retries; past the limit it propagates
// (a consumer then retries the whole message, HTTP returns 500).
public sealed class OrderConcurrencyException(string message, Exception? innerException = null)
    : Exception(message, innerException);
