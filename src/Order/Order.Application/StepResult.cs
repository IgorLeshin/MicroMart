using Order.Domain;

namespace Order.Application;

// What one saga transition decided: the outcome for the caller (HTTP status,
// log line) and the commands to queue when it was Applied.
public sealed record StepResult(TransitionOutcome Outcome, IReadOnlyList<SagaCommand> Commands)
{
    public static StepResult Of(TransitionOutcome outcome) => new(outcome, []);
}
