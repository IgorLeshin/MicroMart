using Order.Application;
using Microsoft.EntityFrameworkCore;

namespace Order.Infrastructure;

public sealed class IdempotencyStore(OrderDbContext context) : IIdempotencyStore
{
    public async Task<Guid?> FindOrderIdAsync(Guid idempotencyKey, CancellationToken cancellationToken)
    {
        var record = await context.IdempotencyRecords.AsNoTracking()
            .SingleOrDefaultAsync(r => r.IdempotencyKey == idempotencyKey, cancellationToken);
        return record?.OrderId;
    }

    public async Task RecordAsync(Guid idempotencyKey, Guid orderId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        context.IdempotencyRecords.Add(new IdempotencyRecord { IdempotencyKey = idempotencyKey, OrderId = orderId, CreatedAt = now });
        await context.SaveChangesAsync(cancellationToken);
    }
}
