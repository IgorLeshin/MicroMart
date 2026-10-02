using Order.Domain;

namespace Order.Application;

// Failed: orders whose transition threw (e.g. still conflicting after
// OrderTransitionRunner.MaxAttempts) - skipped, retried on the next sweep.
// StuckCompensations: sagas Compensating longer than the deadline - logged,
// not acted on (docs/07 timeouts).
public sealed record ExpireOverdueResult(int Expired, IReadOnlyList<Guid> Failed, IReadOnlyList<OrderSaga> StuckCompensations);
