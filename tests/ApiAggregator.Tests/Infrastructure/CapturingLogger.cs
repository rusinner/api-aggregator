using System.Collections.Concurrent;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace ApiAggregator.Tests.Infrastructure;

// Records every log entry (message and full exception text) so tests can assert that secrets
// never reach the logs, and lets tests await entries written by background work.
internal sealed class CapturingLogger<T> : ILogger<T>
{
    private readonly ConcurrentQueue<string> _entries = new();
    private readonly Channel<(LogLevel Level, string Message)> _written = Channel.CreateUnbounded<(LogLevel, string)>();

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
        var message = formatter(state, exception);
        _entries.Enqueue($"{message} {exception}");
        _written.Writer.TryWrite((logLevel, message));
    }

    // Waits for the next entry in write order; the timeout only stops a broken test from hanging.
    public async Task<(LogLevel Level, string Message)> NextEntryAsync(CancellationToken cancellationToken) =>
        await _written.Reader.ReadAsync(cancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
}
