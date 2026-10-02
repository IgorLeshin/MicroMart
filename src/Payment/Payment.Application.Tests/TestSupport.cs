using System.Text.Json;

namespace Payment.Application.Tests;

internal static class TestSupport
{
    public static readonly DateTimeOffset Now = new(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);

    public static TimeProvider FixedClock()
    {
        var timeProvider = Substitute.For<TimeProvider>();
        timeProvider.GetUtcNow().Returns(Now);
        return timeProvider;
    }

    public static JsonElement Envelope(PendingEvent pendingEvent) =>
        JsonDocument.Parse(pendingEvent.Payload).RootElement.Clone();
}
