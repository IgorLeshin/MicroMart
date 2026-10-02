using Microsoft.Extensions.Logging;

namespace Order.Infrastructure.Tests;

// Records what a handler logs (same helper as Payment's tests - test code
// is not shared between services). Ignored replies and stuck compensations
// are visible only through these logs, so tests check them; NullLogger
// would also skip the [LoggerMessage] bodies (IsEnabled is false).
internal sealed class ListLogger<T> : ILogger<T>
{
    public List<(LogLevel Level, string Message)> Entries { get; } = [];

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        Entries.Add((logLevel, formatter(state, exception)));
}
