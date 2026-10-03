using BuildingBlocks.Messaging;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Payment.Application;
using Payment.Domain;

namespace Payment.Infrastructure.Tests;

// The seam between BuildingBlocks.Messaging and Payment: a delivered event
// reaches the payment logic under the eventId of that same event (the dedupe
// key, NFR-ARC-04), and each outcome leaves its log line. What the logic
// itself does is covered by Payment.Application.Tests and PaymentRepositoryTests.
public sealed class MessageHandlerTests
{
    private static readonly Guid OrderId = Guid.Parse("0192f0c8-0000-7000-8000-000000000002");

    private readonly IPaymentRepository _repository = Substitute.For<IPaymentRepository>();
    private readonly IPaymentProvider _provider = Substitute.For<IPaymentProvider>();
    private readonly ListLogger<ChargePaymentMessageHandler> _chargeLog = new();
    private readonly ListLogger<RefundPaymentMessageHandler> _refundLog = new();

    private ChargePaymentMessageHandler ChargeHandler() =>
        new(new ChargePaymentHandler(_repository, _provider, TimeProvider.System), _chargeLog);

    private RefundPaymentMessageHandler RefundHandler() =>
        new(new RefundPaymentHandler(_repository, _provider, TimeProvider.System), _refundLog);

    [Fact]
    public async Task ChargePayment_IsCheckedForDuplicatesUnderItsEventIdAndADuplicateIsOnlyLogged()
    {
        _repository.IsProcessedAsync(default, default).ReturnsForAnyArgs(true);

        await ChargeHandler().HandleAsync(ChargeMessage(), CancellationToken.None);

        await _repository.Received(1).IsProcessedAsync(Guid.Parse("0192f0c8-0000-7000-8000-000000000021"), Arg.Any<CancellationToken>());
        await _provider.DidNotReceiveWithAnyArgs().ChargeAsync(default, default!, default);
        _chargeLog.Entries.ShouldHaveSingleItem().Level.ShouldBe(LogLevel.Debug);
    }

    [Fact]
    public async Task ChargePayment_ChargesTheAmountFromTheEventWithoutLoggingASuccess()
    {
        _provider.ChargeAsync(default, default!, default).ReturnsForAnyArgs(ChargeOutcome.Approved);

        await ChargeHandler().HandleAsync(ChargeMessage(), CancellationToken.None);

        await _provider.Received(1).ChargeAsync(OrderId, Money.Create(12.50m, "EUR"), Arg.Any<CancellationToken>());
        _chargeLog.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task ChargePayment_WhenDeclined_LogsTheFailedCharge()
    {
        _provider.ChargeAsync(default, default!, default).ReturnsForAnyArgs(ChargeOutcome.Declined);

        await ChargeHandler().HandleAsync(ChargeMessage(), CancellationToken.None);

        var entry = _chargeLog.Entries.ShouldHaveSingleItem();
        entry.Level.ShouldBe(LogLevel.Information);
        entry.Message.ShouldContain(OrderId.ToString());
    }

    [Fact]
    public async Task ChargePayment_ForAnAlreadyChargedOrder_WarnsInsteadOfCharging()
    {
        _repository.GetByOrderIdAsync(OrderId, Arg.Any<CancellationToken>())
            .Returns(OrderPayment.Succeeded(OrderId, Money.Create(12.50m, "EUR"), DateTimeOffset.UtcNow));

        await ChargeHandler().HandleAsync(ChargeMessage(), CancellationToken.None);

        await _provider.DidNotReceiveWithAnyArgs().ChargeAsync(default, default!, default);
        _chargeLog.Entries.ShouldHaveSingleItem().Level.ShouldBe(LogLevel.Warning);
    }

    [Fact]
    public async Task RefundPayment_IsCheckedForDuplicatesUnderItsEventId()
    {
        _repository.IsProcessedAsync(default, default).ReturnsForAnyArgs(true);

        await RefundHandler().HandleAsync(RefundMessage(), CancellationToken.None);

        await _repository.Received(1).IsProcessedAsync(Guid.Parse("0192f0c8-0000-7000-8000-000000000031"), Arg.Any<CancellationToken>());
        _refundLog.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task RefundPayment_ForASucceededPayment_RefundsAndLogsIt()
    {
        _repository.GetByOrderIdAsync(OrderId, Arg.Any<CancellationToken>())
            .Returns(OrderPayment.Succeeded(OrderId, Money.Create(12.50m, "EUR"), DateTimeOffset.UtcNow));

        await RefundHandler().HandleAsync(RefundMessage(), CancellationToken.None);

        await _provider.Received(1).RefundAsync(OrderId, Money.Create(12.50m, "EUR"), Arg.Any<CancellationToken>());
        _refundLog.Entries.ShouldHaveSingleItem().Level.ShouldBe(LogLevel.Information);
    }

    private static ConsumedEvent ChargeMessage() =>
        Message(ChargePaymentMessageHandler.EventType, ChargePaymentCommandParserTests.Payload);

    private static ConsumedEvent RefundMessage() =>
        Message(RefundPaymentMessageHandler.EventType, RefundPaymentCommandParserTests.Payload);

    private static ConsumedEvent Message(string eventType, string payload) =>
        new(Guid.CreateVersion7(), eventType, "payments.commands.v1", OrderId.ToString(), payload);
}
