using Order.Application;
using Microsoft.EntityFrameworkCore;

namespace Order.Infrastructure;

public sealed class IdempotencyStore(OrderDbContext context) : IIdempotencyStore
{
    public async Task<Guid?> FindOrderIdAsync(Guid userId, Guid idempotencyKey, CancellationToken cancellationToken)
    {
        var record = await context.IdempotencyRecords.AsNoTracking()
            .SingleOrDefaultAsync(r => r.UserId == userId && r.IdempotencyKey == idempotencyKey, cancellationToken);
        return record?.OrderId;
    }
}
