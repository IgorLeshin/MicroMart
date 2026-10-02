namespace Order.Domain;

// Result of a CustomerOrder status transition (docs/07 state machine).
public enum TransitionOutcome
{
    // The status changed; the caller persists it and publishes what follows.
    Applied,

    // Already in the target status: a repeated HTTP call (200, nothing
    // published) or a redelivered event.
    AlreadyInState,

    // The current status does not allow it: HTTP 409, an event is ignored
    // (the other side compensates, docs/07 races).
    NotAllowed,
}
