namespace Order.Application;

// Failed: orders whose transition threw (e.g. still conflicting after
// OrderTransitionRunner.MaxAttempts) - skipped, retried on the next sweep.
public sealed record ExpireOverdueResult(int Expired, IReadOnlyList<Guid> Failed);
