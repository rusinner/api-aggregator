using ApiAggregator.Core.Interfaces;
using ApiAggregator.Core.Models;

namespace ApiAggregator.Tests.Core;

// Hand-written test double: each test supplies the fetch behaviour as a delegate,
// which keeps async coordination (TaskCompletionSource, cancellation) easy to read.
internal sealed class FakeApiClient(
    string name,
    Func<AggregationQuery, CancellationToken, Task<IReadOnlyList<AggregatedItem>>> fetch,
    string? skipReason = null) : IExternalApiClient
{
    private int _callCount;

    public string Name { get; } = name;

    public int CallCount => Volatile.Read(ref _callCount);

    public string? GetSkipReason(AggregationQuery query) => skipReason;

    public Task<IReadOnlyList<AggregatedItem>> FetchAsync(AggregationQuery query, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _callCount);
        return fetch(query, cancellationToken);
    }

    public static FakeApiClient Returning(string name, params AggregatedItem[] items) =>
        new(name, (_, _) => Task.FromResult<IReadOnlyList<AggregatedItem>>(items));

    public static FakeApiClient Throwing(string name, Exception exception) =>
        new(name, (_, _) => Task.FromException<IReadOnlyList<AggregatedItem>>(exception));
}
