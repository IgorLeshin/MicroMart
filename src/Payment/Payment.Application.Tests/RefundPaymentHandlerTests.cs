using Payment.Domain;

namespace Payment.Application.Tests;

public sealed class RefundPaymentHandlerTests
{
    private static readonly Money Amount = Money.Create(12.50m, "EUR");

    private readonly FakePaymentRepository _repository = new();
    private readonly IPaymentProvider _provider = Substitute.For<IPaymentProvider>();
    private readonly RefundPaymentHandler _handler;

    public RefundPaymentHandlerTests() =>
        _handler = new RefundPaymentHandler(_repository, _provider, TestSupport.FixedClock());

    private OrderPayment AddPayment(OrderPayment payment)
    {
        _repository.Payments.Add(payment.OrderId, payment);
        return payment;
    }

    [Fact]
    public async Task HandleAsync_ForASucceededPayment_RefundsThroughTheProviderAndMarksItRefunded()
    {
        var payment = AddPayment(OrderPayment.Succeeded(Guid.CreateVersion7(), Amount, TestSupport.Now));
        var command = new RefundPaymentCommand(Guid.CreateVersion7(), payment.OrderId);

        var outcome = await _handler.HandleAsync(command);

        outcome.ShouldBe(RefundPaymentOutcome.Refunded);
        await _provider.Received(1).RefundAsync(payment.OrderId, Amount, Arg.Any<CancellationToken>());
        payment.Status.ShouldBe(PaymentStatus.Refunded);
        _repository.ProcessedEventIds.ShouldContain(command.EventId);
        _repository.Saves.ShouldBe(1);
        var answer = _repository.Outbox.ShouldHaveSingleItem();
        answer.Type.ShouldBe("payment.refunded");
        answer.Key.ShouldBe(payment.OrderId.ToString());
        answer.Payload.ShouldContain("\"outcome\":\"Refunded\"");
        answer.Payload.ShouldContain($"\"paymentId\":\"{payment.Id}\"");
        answer.Payload.ShouldContain($"\"causationId\":\"{command.EventId}\"");
    }

    [Fact]
    public async Task HandleAsync_ForAFailedPayment_DoesNothingButMarkTheEventProcessed()
    {
        var payment = AddPayment(OrderPayment.Failed(Guid.CreateVersion7(), Amount, PaymentFailureReason.Declined, TestSupport.Now));
        var command = new RefundPaymentCommand(Guid.CreateVersion7(), payment.OrderId);

        var outcome = await _handler.HandleAsync(command);

        outcome.ShouldBe(RefundPaymentOutcome.NothingToRefund);
        await _provider.DidNotReceiveWithAnyArgs().RefundAsync(default, default!, default);
        payment.Status.ShouldBe(PaymentStatus.Failed);
        _repository.ProcessedEventIds.ShouldContain(command.EventId);
        var answer = _repository.Outbox.ShouldHaveSingleItem().Payload;
        answer.ShouldContain("\"outcome\":\"NothingToRefund\"");
        answer.ShouldNotContain("paymentId");
    }

    [Fact]
    public async Task HandleAsync_ForAnAlreadyRefundedPayment_DoesNotRefundAgain()
    {
        var payment = AddPayment(OrderPayment.Succeeded(Guid.CreateVersion7(), Amount, TestSupport.Now));
        payment.MarkRefunded(TestSupport.Now);

        var outcome = await _handler.HandleAsync(new RefundPaymentCommand(Guid.CreateVersion7(), payment.OrderId));

        outcome.ShouldBe(RefundPaymentOutcome.NothingToRefund);
        await _provider.DidNotReceiveWithAnyArgs().RefundAsync(default, default!, default);
        var answer = _repository.Outbox.ShouldHaveSingleItem().Payload;
        answer.ShouldContain("\"outcome\":\"NothingToRefund\"");
        answer.ShouldNotContain("paymentId");
    }

    // The orchestrator sends refund-payment when a charge may still be in
    // flight (docs/07 races); with no payment the answer is NothingToRefund.
    [Fact]
    public async Task HandleAsync_ForAnOrderWithoutAPayment_AnswersNothingToRefund()
    {
        var command = new RefundPaymentCommand(Guid.CreateVersion7(), Guid.CreateVersion7());

        var outcome = await _handler.HandleAsync(command);

        outcome.ShouldBe(RefundPaymentOutcome.NothingToRefund);
        _repository.ProcessedEventIds.ShouldContain(command.EventId);
    }

    [Fact]
    public async Task HandleAsync_ForAProcessedEvent_DoesNothing()
    {
        var payment = AddPayment(OrderPayment.Succeeded(Guid.CreateVersion7(), Amount, TestSupport.Now));
        var command = new RefundPaymentCommand(Guid.CreateVersion7(), payment.OrderId);
        _repository.ProcessedEventIds.Add(command.EventId);

        var outcome = await _handler.HandleAsync(command);

        outcome.ShouldBe(RefundPaymentOutcome.Duplicate);
        await _provider.DidNotReceiveWithAnyArgs().RefundAsync(default, default!, default);
        payment.Status.ShouldBe(PaymentStatus.Succeeded);
        _repository.Saves.ShouldBe(0);
        _repository.Outbox.ShouldBeEmpty();
    }

    // The provider could not return the money: the payment stays Succeeded
    // and the event unprocessed, so the consumer retries it (then the DLQ).
    [Fact]
    public async Task HandleAsync_WhenTheProviderRefundFails_SavesNothing()
    {
        var payment = AddPayment(OrderPayment.Succeeded(Guid.CreateVersion7(), Amount, TestSupport.Now));
        _provider.RefundAsync(Arg.Any<Guid>(), Arg.Any<Money>(), Arg.Any<CancellationToken>())
            .Returns<Task>(_ => throw new InvalidOperationException("provider down"));

        await Should.ThrowAsync<InvalidOperationException>(() =>
            _handler.HandleAsync(new RefundPaymentCommand(Guid.CreateVersion7(), payment.OrderId)));

        payment.Status.ShouldBe(PaymentStatus.Succeeded);
        _repository.Saves.ShouldBe(0);
        _repository.ProcessedEventIds.ShouldBeEmpty();
    }
}
