namespace Order.Infrastructure.Tests;

public sealed class IdempotencyStoreTests : PostgresIntegrationTestBase
{
    private static readonly DateTimeOffset Now = new(2026, 9, 27, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task FindOrderIdAsync_WithUnknownKey_ReturnsNull()
    {
        await using var context = CreateContext();
        var store = new IdempotencyStore(context);

        var result = await store.FindOrderIdAsync(Guid.CreateVersion7(), CancellationToken.None);

        result.ShouldBeNull();
    }

    [Fact]
    public async Task RecordAsync_ThenFindOrderIdAsync_ReturnsTheRecordedOrderId()
    {
        var idempotencyKey = Guid.CreateVersion7();
        var orderId = Guid.CreateVersion7();

        await using var context = CreateContext();
        var store = new IdempotencyStore(context);
        await store.RecordAsync(idempotencyKey, orderId, Now, CancellationToken.None);

        await using var verifyContext = CreateContext();
        var result = await new IdempotencyStore(verifyContext).FindOrderIdAsync(idempotencyKey, CancellationToken.None);

        result.ShouldBe(orderId);
    }
}
