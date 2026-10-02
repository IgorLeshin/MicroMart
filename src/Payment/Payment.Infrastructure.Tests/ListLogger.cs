using Microsoft.Extensions.Logging;

namespace Payment.Infrastructure.Tests;

// Records what a handler logs. The outcome logs are the only operational
// signal that a charge failed or an order was charged twice, so tests check
// them; NullLogger would also skip the [LoggerMessage] bodies entirely
// (IsEnabled is false), leaving them unexercised.
internal sealed class ListLogger<T> : ILogger<T>
{
    public List<(LogLevel Level, string Message)> Entries { get; } = [];

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        Entries.Add((logLevel, formatter(state, exception)));
}
