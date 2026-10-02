using System.Text.Json;

namespace Order.Application.Tests;

internal static class TestSupport
{
    public static readonly DateTimeOffset Now = new(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);

    public static TimeProvider FixedClock(DateTimeOffset? now = null)
    {
        var timeProvider = Substitute.For<TimeProvider>();
        timeProvider.GetUtcNow().Returns(now ?? Now);
        return timeProvider;
    }

    public static JsonElement Envelope(PendingEvent pendingEvent) =>
        JsonDocument.Parse(pendingEvent.Payload).RootElement.Clone();
}
