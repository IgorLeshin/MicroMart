namespace Payment.Domain;

// The charge for one order (FR-PAY-01/02, docs/07-order-saga.md). Not named
// "Payment": inside other Payment.* namespaces that name resolves to the
// namespace, the same reason Order's aggregate is CustomerOrder.
// Created only after the provider has answered, so there is no Pending
// status: a payment row is the provider's outcome, persisted.
public sealed class OrderPayment
{
    public Guid Id { get; }
    public Guid OrderId { get; }
    public Money Amount { get; } = null!;
    public PaymentStatus Status { get; private set; }
    public PaymentFailureReason? FailureReason { get; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private OrderPayment(Guid orderId, Money amount, PaymentStatus status, PaymentFailureReason? failureReason, DateTimeOffset now)
    {
        if (orderId == Guid.Empty)
        {
            throw new ArgumentException("Payment must belong to an order.", nameof(orderId));
        }

        ArgumentNullException.ThrowIfNull(amount);

        Id = Guid.CreateVersion7(now);
        OrderId = orderId;
        Amount = amount;
        Status = status;
        FailureReason = failureReason;
        CreatedAt = now;
        UpdatedAt = now;
    }

    // Used only by EF Core to materialize rows.
    private OrderPayment()
    {
    }

    // A Succeeded payment holds the customer's money; order.cancelled must
    // give it back (FR-PAY-02). Failed was never charged, Refunded already
    // went back.
    public bool NeedsRefund => Status == PaymentStatus.Succeeded;

    public static OrderPayment Succeeded(Guid orderId, Money amount, DateTimeOffset now) =>
        new(orderId, amount, PaymentStatus.Succeeded, failureReason: null, now);

    public static OrderPayment Failed(Guid orderId, Money amount, PaymentFailureReason reason, DateTimeOffset now)
    {
        if (!Enum.IsDefined(reason))
        {
            throw new ArgumentOutOfRangeException(nameof(reason), reason, "Unknown payment failure reason.");
        }

        return new OrderPayment(orderId, amount, PaymentStatus.Failed, reason, now);
    }

    // Called after the provider has returned the money. The caller checks
    // NeedsRefund first (a redelivered order.cancelled finds Refunded and does
    // nothing), so any other status here is a bug.
    public void MarkRefunded(DateTimeOffset now)
    {
        if (!NeedsRefund)
        {
            throw new InvalidOperationException($"Payment {Id} is {Status}; only a Succeeded payment can be refunded.");
        }

        Status = PaymentStatus.Refunded;
        UpdatedAt = now;
    }
}
