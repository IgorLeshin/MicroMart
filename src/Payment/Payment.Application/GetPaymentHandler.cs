using Payment.Domain;

namespace Payment.Application;

public sealed class GetPaymentHandler(IPaymentRepository repository)
{
    public Task<OrderPayment?> HandleAsync(Guid orderId, CancellationToken cancellationToken = default) =>
        repository.GetByOrderIdAsync(orderId, cancellationToken);
}
