using Payment.Domain;

namespace Payment.Application.Tests;

public sealed class ChargePaymentHandlerTests
{
    private static readonly Money Amount = Money.Create(12.50m, "EUR");

    private readonly FakePaymentRepository _repository = new();
    private readonly IPaymentProvider _provider = Substitute.For<IPaymentProvider>();
    private readonly ChargePaymentHandler _handler;

    public ChargePaymentHandlerTests() =>
        _handler = new ChargePaymentHandler(_repository, _provider, TestSupport.FixedClock());

    private static ChargePaymentCommand NewCommand() => new(Guid.CreateVersion7(), Guid.CreateVersion7(), Amount);

    private void ProviderAnswers(ChargeOutcome outcome) =>
        _provider.ChargeAsync(Arg.Any<Guid>(), Arg.Any<Money>(), Arg.Any<CancellationToken>()).Returns(outcome);

    [Fact]
    public async Task HandleAsync_WhenApproved_StoresSucceededPaymentAndQueuesPaymentSucceededInOneSave()
    {
        ProviderAnswers(ChargeOutcome.Approved);
        var command = NewCommand();

        var outcome = await _handler.HandleAsync(command);

        outcome.ShouldBe(ChargePaymentOutcome.Succeeded);
        _repository.Saves.ShouldBe(1);
        var payment = _repository.Payments[command.OrderId];
        payment.Status.ShouldBe(PaymentStatus.Succeeded);
        payment.Amount.ShouldBe(Amount);
        _repository.ProcessedEventIds.ShouldContain(command.EventId);

        var queued = _repository.Outbox.ShouldHaveSingleItem();
        queued.Type.ShouldBe(PaymentEvents.SucceededType);
        queued.Key.ShouldBe(command.OrderId.ToString());
        var envelope = TestSupport.Envelope(queued);
        envelope.GetProperty("causationId").GetGuid().ShouldBe(command.EventId);
        envelope.GetProperty("correlationId").GetGuid().ShouldBe(command.OrderId);
        var data = envelope.GetProperty("data");
        data.GetProperty("paymentId").GetGuid().ShouldBe(payment.Id);
        data.GetProperty("amount").GetProperty("amount").GetString().ShouldBe("12.50");
        data.GetProperty("amount").GetProperty("currency").GetString().ShouldBe("EUR");
    }

    // The idempotency key the provider gets is the orderId (docs/07).
    [Fact]
    public async Task HandleAsync_CallsTheProviderWithTheOrderIdAndAmount()
    {
        ProviderAnswers(ChargeOutcome.Approved);
        var command = NewCommand();

        await _handler.HandleAsync(command);

        await _provider.Received(1).ChargeAsync(command.OrderId, Amount, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(ChargeOutcome.Declined, PaymentFailureReason.Declined)]
    [InlineData(ChargeOutcome.ProviderTimeout, PaymentFailureReason.ProviderTimeout)]
    [InlineData(ChargeOutcome.ProviderError, PaymentFailureReason.ProviderError)]
    public async Task HandleAsync_WhenNotApproved_StoresFailedPaymentAndQueuesPaymentFailed(
        ChargeOutcome providerOutcome, PaymentFailureReason expectedReason)
    {
        ProviderAnswers(providerOutcome);
        var command = NewCommand();

        var outcome = await _handler.HandleAsync(command);

        outcome.ShouldBe(ChargePaymentOutcome.Failed);
        var payment = _repository.Payments[command.OrderId];
        payment.Status.ShouldBe(PaymentStatus.Failed);
        payment.FailureReason.ShouldBe(expectedReason);
        var queued = _repository.Outbox.ShouldHaveSingleItem();
        queued.Type.ShouldBe(PaymentEvents.FailedType);
        TestSupport.Envelope(queued).GetProperty("data").GetProperty("reason").GetString().ShouldBe(expectedReason.ToString());
    }

    [Fact]
    public async Task HandleAsync_ForAProcessedEvent_DoesNotCallTheProviderOrSave()
    {
        var command = NewCommand();
        _repository.ProcessedEventIds.Add(command.EventId);

        var outcome = await _handler.HandleAsync(command);

        outcome.ShouldBe(ChargePaymentOutcome.Duplicate);
        await _provider.DidNotReceiveWithAnyArgs().ChargeAsync(default, default!, default);
        _repository.Saves.ShouldBe(0);
    }

    // A different eventId for an order that is already paid (e.g. Order
    // re-published after a crash): never charge twice.
    [Fact]
    public async Task HandleAsync_ForAnOrderWithAPayment_DoesNotChargeAgainButMarksTheEventProcessed()
    {
        var command = NewCommand();
        var existing = OrderPayment.Succeeded(command.OrderId, Amount, TestSupport.Now);
        _repository.Payments.Add(command.OrderId, existing);

        var outcome = await _handler.HandleAsync(command);

        outcome.ShouldBe(ChargePaymentOutcome.AlreadyCharged);
        await _provider.DidNotReceiveWithAnyArgs().ChargeAsync(default, default!, default);
        _repository.Outbox.ShouldBeEmpty();
        _repository.ProcessedEventIds.ShouldContain(command.EventId);
        _repository.Payments[command.OrderId].ShouldBeSameAs(existing);
    }

    // Shutdown mid-charge: nothing recorded, so the redelivered event charges
    // (with the same idempotency key) instead of being skipped as processed.
    [Fact]
    public async Task HandleAsync_WhenTheProviderCallIsCancelled_SavesNothing()
    {
        _provider.ChargeAsync(Arg.Any<Guid>(), Arg.Any<Money>(), Arg.Any<CancellationToken>())
            .Returns<ChargeOutcome>(_ => throw new OperationCanceledException());

        await Should.ThrowAsync<OperationCanceledException>(() => _handler.HandleAsync(NewCommand()));

        _repository.Saves.ShouldBe(0);
        _repository.ProcessedEventIds.ShouldBeEmpty();
    }
}
