namespace Order.Domain;

// Result of one OrderSaga step: whether the saga moved and which commands
// to send because of it. Ignored = the trigger does not fit the current
// state (docs/07 races) - nothing changed, nothing to send.
public sealed record SagaStep(bool Applied, IReadOnlyList<SagaCommand> Commands)
{
    public static SagaStep Ignored { get; } = new(false, []);

    internal static SagaStep Moved(params SagaCommand[] commands) => new(true, commands);
}
