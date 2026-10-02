using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BuildingBlocks.Messaging;

// docs/06: <domain>.<aggregate>.v<N> topic per outbox message Type. A Type
// missing from Topics is left unprocessed (and logged), never dropped.
public sealed record OutboxRelayOptions(TimeSpan PollInterval, IReadOnlyDictionary<string, string> Topics);

// NFR-ARC-03's other half: the repository only guarantees a pending
// outbox_messages row exists; this polls them and actually gets each one to
// Kafka, then stamps ProcessedAt. At-least-once delivery (docs/06): a crash
// between ProduceAsync succeeding and ProcessedAt committing redelivers the
// same message on the next pass - consumers are required to be idempotent
// (NFR-ARC-04), not this relay's job to prevent. Generic over the service's
// own DbContext (moved from Order.Infrastructure in phase 6, behavior
// unchanged).
public sealed partial class OutboxRelayService<TContext>(
    IServiceScopeFactory scopeFactory,
    IEventPublisher publisher,
    TimeProvider timeProvider,
    OutboxRelayOptions options,
    ILogger<OutboxRelayService<TContext>> logger) : BackgroundService
    where TContext : DbContext
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.PollInterval, timeProvider);
        do
        {
            await RunOnceAsync(stoppingToken);
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    // Public, not private: unit-tested directly without exercising the
    // PeriodicTimer loop itself.
    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<TContext>();

        try
        {
            var pending = await context.Set<OutboxMessage>()
                .Where(m => m.ProcessedAt == null)
                .OrderBy(m => m.OccurredAt)
                .ToListAsync(cancellationToken);

            foreach (var message in pending)
            {
                if (!options.Topics.TryGetValue(message.Type, out var topic))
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
            // A failed pass (broker down, transient DB error) must not crash
            // the host - BackgroundService's default exception behavior is
            // StopHost, which would take down every endpoint of the service.
            LogRelayPassFailed(ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No Kafka topic mapped for outbox message type {Type} (id {Id}); leaving it unprocessed.")]
    private partial void LogUnknownMessageType(string type, Guid id);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox relay pass failed; will retry on the next poll.")]
    private partial void LogRelayPassFailed(Exception exception);
}
