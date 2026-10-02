using Payment.Domain;
using Payment.Infrastructure.Provider;

namespace Payment.Infrastructure.Tests;

public sealed class FakePaymentProviderClientTests
{
    private static readonly Money Amount = Money.Create(12.50m, "EUR");

    private static FakeProviderSettings Settings(FakeProviderMode mode, double failureRate = FakeProviderSettings.DefaultFailureRate)
    {
        FakeProviderSettings.TryCreate(mode.ToString(), failureRate, out var settings).ShouldBeTrue();
        return settings!;
    }

    private static FakePaymentProviderClient Client(FakeProviderSettingsStore store, double random = 0.99) => new(store, () => random);

    [Fact]
    public async Task Succeed_ApprovesTheCharge() =>
        (await Client(new(Settings(FakeProviderMode.Succeed))).ChargeAsync(Guid.CreateVersion7(), Amount, CancellationToken.None)).ShouldBeTrue();

    [Fact]
    public async Task Decline_DeclinesTheCharge() =>
        (await Client(new(Settings(FakeProviderMode.Decline))).ChargeAsync(Guid.CreateVersion7(), Amount, CancellationToken.None)).ShouldBeFalse();

    [Fact]
    public async Task Timeout_NeverAnswersUntilCancelled()
    {
        var client = Client(new(Settings(FakeProviderMode.Timeout)));
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Should.ThrowAsync<OperationCanceledException>(() => client.ChargeAsync(Guid.CreateVersion7(), Amount, cts.Token));
    }

    [Theory]
    [InlineData(0.49, true)]
    [InlineData(0.50, false)]
    public async Task Random_FailsTransientlyWhenTheDrawIsBelowTheRate(double draw, bool fails)
    {
        var client = Client(new(Settings(FakeProviderMode.Random, failureRate: 0.5)), random: draw);

        var charge = () => client.ChargeAsync(Guid.CreateVersion7(), Amount, CancellationToken.None);

        if (fails)
        {
            await Should.ThrowAsync<PaymentProviderUnavailableException>(charge);
        }
        else
        {
            (await charge()).ShouldBeTrue();
        }
    }

    // Idempotency key (docs/07): a repeated charge gets the first answer
    // back, even after the mode was switched in between.
    [Fact]
    public async Task RepeatedChargeWithTheSameKey_ReturnsTheFirstAnswer()
    {
        var store = new FakeProviderSettingsStore(Settings(FakeProviderMode.Decline));
        var client = Client(store);
        var key = Guid.CreateVersion7();
        (await client.ChargeAsync(key, Amount, CancellationToken.None)).ShouldBeFalse();

        store.Set(Settings(FakeProviderMode.Succeed));

        (await client.ChargeAsync(key, Amount, CancellationToken.None)).ShouldBeFalse();
        (await client.ChargeAsync(Guid.CreateVersion7(), Amount, CancellationToken.None)).ShouldBeTrue();
    }

    // A transient failure is not an answer: the retry decides afresh.
    [Fact]
    public async Task TransientFailure_IsNotRemembered()
    {
        var store = new FakeProviderSettingsStore(Settings(FakeProviderMode.Random, failureRate: 1));
        var client = Client(store);
        var key = Guid.CreateVersion7();
        await Should.ThrowAsync<PaymentProviderUnavailableException>(() => client.ChargeAsync(key, Amount, CancellationToken.None));

        store.Set(Settings(FakeProviderMode.Succeed));

        (await client.ChargeAsync(key, Amount, CancellationToken.None)).ShouldBeTrue();
    }

    [Theory]
    [InlineData(FakeProviderMode.Decline)]
    [InlineData(FakeProviderMode.Timeout)]
    [InlineData(FakeProviderMode.Random)]
    public async Task Refund_SucceedsInEveryMode(FakeProviderMode mode) =>
        await Client(new(Settings(mode, failureRate: 1))).RefundAsync(Guid.CreateVersion7(), Amount, CancellationToken.None);
}
