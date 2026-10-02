namespace Order.Application;

// What a transition use case ended with. The first three mirror
// Order.Domain.TransitionOutcome; the last two never reached the domain.
public enum TransitionStatus
{
    Applied,
    AlreadyInState,
    NotAllowed,

    // No such order (or, for HTTP, not visible to the caller - FR-IDN-03).
    NotFound,

    // The triggering event was already applied (NFR-ARC-04).
    Duplicate,
}
