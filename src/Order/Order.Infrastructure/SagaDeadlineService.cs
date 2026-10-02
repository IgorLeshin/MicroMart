using Order.Application;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Order.Infrastructure;

// FR-ORD-07: runs ExpireOverdueOrdersHandler every SweepInterval
// (Order__Saga__SweepInterval, default 15 s, docs/07). order-api runs one
// replica (docs/04 HPA), so there is a single sweeper; even with more, the
// xmin check in the transition runner keeps two sweeps from cancelling the
// same order twice.
public sealed partial class SagaDeadlineService(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    TimeSpan sweepInterval,
    ILogger<SagaDeadlineService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(sweepInterval, timeProvider);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await SweepOnceAsync(stoppingToken);
        }
    }

    // Public: tested directly, without waiting for the timer.
    public async Task SweepOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var result = await scope.ServiceProvider.GetRequiredService<ExpireOverdueOrdersHandler>().HandleAsync(cancellationToken);
            if (result.Expired > 0)
            {
                LogExpired(result.Expired);
            }

            foreach (var orderId in result.Failed)
            {
                LogOrderFailed(orderId);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Same reasoning as OutboxRelayService: a failed sweep (database
            // down) must not stop the host; the next tick tries again.
            LogSweepFailed(ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Saga deadline cancelled {Count} overdue order(s) (FR-ORD-07).")]
    private partial void LogExpired(int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Saga deadline could not cancel overdue order {OrderId}; skipped, retried on the next tick.")]
    private partial void LogOrderFailed(Guid orderId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Saga deadline sweep failed; will retry on the next tick.")]
    private partial void LogSweepFailed(Exception exception);
}
