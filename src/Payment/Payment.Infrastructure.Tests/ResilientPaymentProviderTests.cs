using Payment.Application;
using Payment.Domain;
using Payment.Infrastructure.Provider;
using Polly;
using Step = Payment.Infrastructure.Tests.ScriptedProviderClient.Step;

namespace Payment.Infrastructure.Tests;

// The real pipeline from PaymentProviderResilience.Configure, with short
// timings so a test runs in milliseconds; the production values are checked
// separately (Default_MatchesDocs04).
public sealed class ResilientPaymentProviderTests
{
    private static readonly Money Amount = Money.Create(12.50m, "EUR");
    private static readonly PaymentProviderResilienceOptions Fast = new(TimeSpan.FromMilliseconds(50), 3, TimeSpan.FromMilliseconds(1));

    private static ResilientPaymentProvider Provider(ScriptedProviderClient client) =>
        new(client, PaymentProviderResilience.Configure(new ResiliencePipelineBuilder(), Fast).Build());

    [Fact]
    public async Task Approved_OnTheFirstAttempt()
    {
        var client = new ScriptedProviderClient(Step.Approve);

        (await Provider(client).ChargeAsync(Guid.CreateVersion7(), Amount, CancellationToken.None)).ShouldBe(ChargeOutcome.Approved);
        client.Calls.ShouldBe(1);
    }

    // A decline is an answer, not an error: retrying it would only ask again.
    [Fact]
    public async Task Declined_IsNotRetried()
    {
        var client = new ScriptedProviderClient(Step.Decline);

        (await Provider(client).ChargeAsync(Guid.CreateVersion7(), Amount, CancellationToken.None)).ShouldBe(ChargeOutcome.Declined);
        client.Calls.ShouldBe(1);
    }

    [Fact]
    public async Task TransientFailures_AreRetriedUntilTheProviderAnswers()
    {
        var client = new ScriptedProviderClient(Step.Fail, Step.Hang, Step.Approve);

        (await Provider(client).ChargeAsync(Guid.CreateVersion7(), Amount, CancellationToken.None)).ShouldBe(ChargeOutcome.Approved);
        client.Calls.ShouldBe(3);
    }

    [Fact]
    public async Task FailingEveryAttempt_IsAProviderErrorAfterOnePlusThreeRetries()
    {
        var client = new ScriptedProviderClient(Step.Fail);

        (await Provider(client).ChargeAsync(Guid.CreateVersion7(), Amount, CancellationToken.None)).ShouldBe(ChargeOutcome.ProviderError);
        client.Calls.ShouldBe(4);
    }

    [Fact]
    public async Task HangingEveryAttempt_IsAProviderTimeoutAfterOnePlusThreeRetries()
    {
        var client = new ScriptedProviderClient(Step.Hang);

        (await Provider(client).ChargeAsync(Guid.CreateVersion7(), Amount, CancellationToken.None)).ShouldBe(ChargeOutcome.ProviderTimeout);
        client.Calls.ShouldBe(4);
    }

    // Shutdown is not a provider timeout: it must not be recorded as a
    // failed payment (the message is redelivered after restart).
    [Fact]
    public async Task CallerCancellation_PropagatesInsteadOfBecomingAnOutcome()
    {
        var client = new ScriptedProviderClient(Step.Hang);
        var provider = new ResilientPaymentProvider(
            client,
            PaymentProviderResilience.Configure(
                new ResiliencePipelineBuilder(), new(TimeSpan.FromSeconds(30), 3, TimeSpan.FromMilliseconds(1))).Build());
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Should.ThrowAsync<OperationCanceledException>(() => provider.ChargeAsync(Guid.CreateVersion7(), Amount, cts.Token));
    }

    [Fact]
    public async Task Refund_IsRetriedOnTransientFailure()
    {
        var client = new ScriptedProviderClient(Step.Fail, Step.Approve);

        await Provider(client).RefundAsync(Guid.CreateVersion7(), Amount, CancellationToken.None);

        client.Calls.ShouldBe(2);
    }

    [Fact]
    public async Task Refund_ThatKeepsFailing_Throws()
    {
        var client = new ScriptedProviderClient(Step.Fail);

        await Should.ThrowAsync<PaymentProviderUnavailableException>(() =>
            Provider(client).RefundAsync(Guid.CreateVersion7(), Amount, CancellationToken.None));
        client.Calls.ShouldBe(4);
    }

    [Fact]
    public void Default_MatchesDocs04()
    {
        var options = PaymentProviderResilienceOptions.Default;

        options.AttemptTimeout.ShouldBe(TimeSpan.FromSeconds(5));
        options.MaxRetryAttempts.ShouldBe(3);
        options.RetryBaseDelay.ShouldBe(TimeSpan.FromSeconds(2));
    }
}
