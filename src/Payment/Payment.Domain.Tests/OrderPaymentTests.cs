namespace Payment.Domain.Tests;

public sealed class OrderPaymentTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly Money Amount = Money.Create(12.50m, "EUR");

    [Fact]
    public void Succeeded_CreatesSucceededPaymentWithoutFailureReason()
    {
        var orderId = Guid.CreateVersion7();

        var payment = OrderPayment.Succeeded(orderId, Amount, Now);

        payment.Id.ShouldNotBe(Guid.Empty);
        payment.OrderId.ShouldBe(orderId);
        payment.Amount.ShouldBe(Amount);
        payment.Status.ShouldBe(PaymentStatus.Succeeded);
        payment.FailureReason.ShouldBeNull();
        payment.CreatedAt.ShouldBe(Now);
        payment.UpdatedAt.ShouldBe(Now);
    }

    [Theory]
    [InlineData(PaymentFailureReason.Declined)]
    [InlineData(PaymentFailureReason.ProviderTimeout)]
    [InlineData(PaymentFailureReason.ProviderError)]
    public void Failed_CreatesFailedPaymentWithReason(PaymentFailureReason reason)
    {
        var payment = OrderPayment.Failed(Guid.CreateVersion7(), Amount, reason, Now);

        payment.Status.ShouldBe(PaymentStatus.Failed);
        payment.FailureReason.ShouldBe(reason);
    }

    [Fact]
    public void Create_ForEmptyOrderId_Throws()
    {
        Should.Throw<ArgumentException>(() => OrderPayment.Succeeded(Guid.Empty, Amount, Now));
        Should.Throw<ArgumentException>(() => OrderPayment.Failed(Guid.Empty, Amount, PaymentFailureReason.Declined, Now));
    }

    [Fact]
    public void Create_WithoutAmount_Throws() =>
        Should.Throw<ArgumentNullException>(() => OrderPayment.Succeeded(Guid.CreateVersion7(), null!, Now));

    [Fact]
    public void Failed_WithUndefinedReason_Throws() =>
        Should.Throw<ArgumentOutOfRangeException>(() =>
            OrderPayment.Failed(Guid.CreateVersion7(), Amount, (PaymentFailureReason)42, Now));

    [Fact]
    public void NeedsRefund_IsTrueOnlyForSucceeded()
    {
        OrderPayment.Succeeded(Guid.CreateVersion7(), Amount, Now).NeedsRefund.ShouldBeTrue();
        OrderPayment.Failed(Guid.CreateVersion7(), Amount, PaymentFailureReason.Declined, Now).NeedsRefund.ShouldBeFalse();
    }

    [Fact]
    public void MarkRefunded_FromSucceeded_MovesToRefunded()
    {
        var payment = OrderPayment.Succeeded(Guid.CreateVersion7(), Amount, Now);
        var later = Now.AddMinutes(1);

        payment.MarkRefunded(later);

        payment.Status.ShouldBe(PaymentStatus.Refunded);
        payment.NeedsRefund.ShouldBeFalse();
        payment.UpdatedAt.ShouldBe(later);
        payment.CreatedAt.ShouldBe(Now);
    }

    // Failed was never charged: the caller checks NeedsRefund first, so
    // reaching here is a bug, not a business case.
    [Fact]
    public void MarkRefunded_FromFailed_Throws()
    {
        var payment = OrderPayment.Failed(Guid.CreateVersion7(), Amount, PaymentFailureReason.Declined, Now);

        Should.Throw<InvalidOperationException>(() => payment.MarkRefunded(Now));
    }

    [Fact]
    public void MarkRefunded_Twice_Throws()
    {
        var payment = OrderPayment.Succeeded(Guid.CreateVersion7(), Amount, Now);
        payment.MarkRefunded(Now);

        Should.Throw<InvalidOperationException>(() => payment.MarkRefunded(Now));
    }
}
