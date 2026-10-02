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
    private readonly ListLogger<OrderConfirmedMessageHandler> _confirmedLog = new();
    private readonly ListLogger<OrderCancelledMessageHandler> _cancelledLog = new();

    private OrderConfirmedMessageHandler ConfirmedHandler() =>
        new(new ChargePaymentHandler(_repository, _provider, TimeProvider.System), _confirmedLog);

    private OrderCancelledMessageHandler CancelledHandler() =>
        new(new RefundPaymentHandler(_repository, _provider, TimeProvider.System), _cancelledLog);

    [Fact]
    public async Task OrderConfirmed_IsCheckedForDuplicatesUnderItsEventIdAndADuplicateIsOnlyLogged()
    {
        _repository.IsProcessedAsync(default, default).ReturnsForAnyArgs(true);

        await ConfirmedHandler().HandleAsync(ConfirmedMessage(), CancellationToken.None);

        await _repository.Received(1).IsProcessedAsync(Guid.Parse("0192f0c8-0000-7000-8000-000000000021"), Arg.Any<CancellationToken>());
        await _provider.DidNotReceiveWithAnyArgs().ChargeAsync(default, default!, default);
        _confirmedLog.Entries.ShouldHaveSingleItem().Level.ShouldBe(LogLevel.Debug);
    }

    [Fact]
    public async Task OrderConfirmed_ChargesTheAmountFromTheEventWithoutLoggingASuccess()
    {
        _provider.ChargeAsync(default, default!, default).ReturnsForAnyArgs(ChargeOutcome.Approved);

        await ConfirmedHandler().HandleAsync(ConfirmedMessage(), CancellationToken.None);

        await _provider.Received(1).ChargeAsync(OrderId, Money.Create(12.50m, "EUR"), Arg.Any<CancellationToken>());
        _confirmedLog.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task OrderConfirmed_WhenDeclined_LogsTheFailedCharge()
    {
        _provider.ChargeAsync(default, default!, default).ReturnsForAnyArgs(ChargeOutcome.Declined);

        await ConfirmedHandler().HandleAsync(ConfirmedMessage(), CancellationToken.None);

        var entry = _confirmedLog.Entries.ShouldHaveSingleItem();
        entry.Level.ShouldBe(LogLevel.Information);
        entry.Message.ShouldContain(OrderId.ToString());
    }

    [Fact]
    public async Task OrderConfirmed_ForAnAlreadyChargedOrder_WarnsInsteadOfCharging()
    {
        _repository.GetByOrderIdAsync(OrderId, Arg.Any<CancellationToken>())
            .Returns(OrderPayment.Succeeded(OrderId, Money.Create(12.50m, "EUR"), DateTimeOffset.UtcNow));

        await ConfirmedHandler().HandleAsync(ConfirmedMessage(), CancellationToken.None);

        await _provider.DidNotReceiveWithAnyArgs().ChargeAsync(default, default!, default);
        _confirmedLog.Entries.ShouldHaveSingleItem().Level.ShouldBe(LogLevel.Warning);
    }

    [Fact]
    public async Task OrderCancelled_IsCheckedForDuplicatesUnderItsEventId()
    {
        _repository.IsProcessedAsync(default, default).ReturnsForAnyArgs(true);

        await CancelledHandler().HandleAsync(CancelledMessage(), CancellationToken.None);

        await _repository.Received(1).IsProcessedAsync(Guid.Parse("0192f0c8-0000-7000-8000-000000000031"), Arg.Any<CancellationToken>());
        _cancelledLog.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task OrderCancelled_ForASucceededPayment_RefundsAndLogsIt()
    {
        _repository.GetByOrderIdAsync(OrderId, Arg.Any<CancellationToken>())
            .Returns(OrderPayment.Succeeded(OrderId, Money.Create(12.50m, "EUR"), DateTimeOffset.UtcNow));

        await CancelledHandler().HandleAsync(CancelledMessage(), CancellationToken.None);

        await _provider.Received(1).RefundAsync(OrderId, Money.Create(12.50m, "EUR"), Arg.Any<CancellationToken>());
        _cancelledLog.Entries.ShouldHaveSingleItem().Level.ShouldBe(LogLevel.Information);
    }

    private static ConsumedEvent ConfirmedMessage() =>
        Message(OrderConfirmedMessageHandler.EventType, OrderConfirmedEventParserTests.Payload);

    private static ConsumedEvent CancelledMessage() =>
        Message(OrderCancelledMessageHandler.EventType, OrderCancelledEventParserTests.Payload);

    private static ConsumedEvent Message(string eventType, string payload) =>
        new(Guid.CreateVersion7(), eventType, "orders.order.v1", OrderId.ToString(), payload);
}
