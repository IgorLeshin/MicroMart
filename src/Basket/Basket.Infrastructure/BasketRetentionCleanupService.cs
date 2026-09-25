using Basket.Application;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Basket.Infrastructure;

// FR-BSK-02: baskets untouched for RetentionPeriod are purged from Postgres.
// CustomerBasket.UpdatedAt (added in PR-0028 specifically for this) sat
// unused until now - closing that gap, Phase 2 closing review, PR-0038.
// Runs inside Basket.Api's own process (IHostedService), not a separate job:
// this project has no scheduler/queue infra yet (Kafka is phase 3+), and a
// daily in-process sweep is proportionate for a single-instance service.
public sealed partial class BasketRetentionCleanupService(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    TimeSpan retentionPeriod,
    TimeSpan checkInterval,
    ILogger<BasketRetentionCleanupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Runs once immediately (fast feedback on startup, including in
        // live verification), then on the interval - not wait-then-run.
        using var timer = new PeriodicTimer(checkInterval, timeProvider);
        do
        {
            await RunOnceAsync(stoppingToken);
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    // Public, not private: unit-tested directly (BasketRetentionCleanupServiceTests)
    // without exercising the PeriodicTimer loop itself, which is thin
    // framework wiring, not logic worth testing on its own. This project has
    // no InternalsVisibleTo precedent, so `internal` would need introducing
    // a new pattern just for this one method.
    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IBasketRepository>();
        var cutoff = timeProvider.GetUtcNow() - retentionPeriod;
        try
        {
            var deleted = await repository.DeleteStaleAsync(cutoff, cancellationToken);
            if (deleted > 0)
            {
                LogDeleted(deleted, cutoff, retentionPeriod.TotalDays);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A failed cleanup pass must never take down Basket.Api itself
            // (code-reviewer, PR-0038, HIGH): BackgroundService's default
            // BackgroundServiceExceptionBehavior is StopHost since .NET 6 -
            // an unhandled exception here would stop every basket endpoint,
            // not just skip one maintenance sweep, and this runs immediately
            // on startup, so a transient DB blip right then could even
            // prevent the process from coming up at all. A real caller
            // cancellation (app shutdown) still propagates via the `when` guard.
            LogCleanupFailed(ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} basket(s) inactive since before {Cutoff:o} (retention: {Days} day(s)).")]
    private partial void LogDeleted(int count, DateTimeOffset cutoff, double days);

    [LoggerMessage(Level = LogLevel.Error, Message = "Basket retention cleanup pass failed; will retry on the next scheduled run.")]
    private partial void LogCleanupFailed(Exception exception);
}
