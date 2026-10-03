using Payment.Application;

namespace Payment.Infrastructure;

// docs/06: <domain>.<aggregate>.v<N>. Which topic each outbox message Type
// goes to - the relay leaves a Type missing here unprocessed. Public so a
// test can check that every type PaymentEvents builds has a topic.
public static class PaymentEventTopics
{
    public const string Payments = "payments.payment.v1";

    public static readonly IReadOnlyDictionary<string, string> ByEventType = new Dictionary<string, string>
    {
        [PaymentEvents.SucceededType] = Payments,
        [PaymentEvents.FailedType] = Payments,
        [PaymentEvents.RefundedType] = Payments,
    };
}
