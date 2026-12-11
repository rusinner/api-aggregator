using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace ApiAggregator.Tests.Infrastructure;

// Records every log entry (message and full exception text) so tests can assert
// that secrets never reach the logs.
internal sealed class CapturingLogger<T> : ILogger<T>
{
    private readonly ConcurrentQueue<string> _entries = new();

    public IReadOnlyCollection<string> Entries => _entries;

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        ArgumentNullException.ThrowIfNull(formatter);
        _entries.Enqueue($"{formatter(state, exception)} {exception}");
    }
}
