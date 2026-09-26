using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Order.Infrastructure;

// NFR-ARC-03's other half: IOrderRepository.AddAsync only guarantees a
// pending row exists; this polls outbox_messages and actually gets each one
// to Kafka, then stamps ProcessedAt. At-least-once delivery
// (06-api-and-event-conventions.md): a crash between ProduceAsync succeeding
// and ProcessedAt committing redelivers the same message on the next pass -
// consumers are required to be idempotent (NFR-ARC-04), not this relay's job
// to prevent. Same shape as Basket.Infrastructure.BasketRetentionCleanupService.
public sealed partial class OutboxRelayService(
    IServiceScopeFactory scopeFactory,
    IEventPublisher publisher,
    TimeProvider timeProvider,
    TimeSpan pollInterval,
    ILogger<OutboxRelayService> logger) : BackgroundService
{
    // 06-api-and-event-conventions.md: <domain>.<aggregate>.v<N>. Add an
    // entry here whenever a new outbox message Type is introduced.
    private static readonly Dictionary<string, string> Topics = new()
    {
        ["order.created"] = "orders.order.v1",
    };

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(pollInterval, timeProvider);
        do
        {
            await RunOnceAsync(stoppingToken);
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    // Public, not private: unit-tested directly (OutboxRelayServiceTests)
    // without exercising the PeriodicTimer loop itself, same reasoning as
    // Basket.Infrastructure.BasketRetentionCleanupService.RunOnceAsync.
    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<OrderDbContext>();

        try
        {
            var pending = await context.OutboxMessages
                .Where(m => m.ProcessedAt == null)
                .OrderBy(m => m.OccurredAt)
                .ToListAsync(cancellationToken);

            foreach (var message in pending)
            {
                if (!Topics.TryGetValue(message.Type, out var topic))
                {
                    LogUnknownMessageType(message.Type, message.Id);
                    continue;
                }

                await publisher.PublishAsync(topic, message.Key, message.Payload, cancellationToken);
                message.ProcessedAt = timeProvider.GetUtcNow();
            }

            if (pending.Count > 0)
            {
                await context.SaveChangesAsync(cancellationToken);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Same reasoning as BasketRetentionCleanupService.RunOnceAsync: a
            // failed pass (broker down, transient DB error) must not crash
            // Order.Api - BackgroundService's default exception behavior is
            // StopHost, which would take down every order endpoint too.
            LogRelayPassFailed(ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No Kafka topic mapped for outbox message type {Type} (id {Id}); leaving it unprocessed.")]
    private partial void LogUnknownMessageType(string type, Guid id);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox relay pass failed; will retry on the next poll.")]
    private partial void LogRelayPassFailed(Exception exception);
}
