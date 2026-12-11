using System.Diagnostics;
using ApiAggregator.Core.Interfaces;
using ApiAggregator.Core.Models;
using Microsoft.Extensions.Logging;

namespace ApiAggregator.Core.Services;

// Calls every registered source in parallel, isolates each call so one failure never fails
// the whole request, then filters and sorts the combined items.
public sealed partial class AggregationService(
    IEnumerable<IExternalApiClient> clients,
    ILogger<AggregationService> logger) : IAggregationService
{
    internal const string TimeoutMessage = "The source did not respond in time.";
    internal const string FailureMessage = "The source request failed.";

    private readonly IReadOnlyList<IExternalApiClient> _clients = [.. clients];

    public async Task<AggregationResponse> AggregateAsync(AggregationQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        // All calls start before any is awaited, so total latency is the slowest source,
        // not the sum of all sources.
        var results = await Task.WhenAll(
            _clients.Select(client => FetchFromSourceAsync(client, query, cancellationToken)));

        var allItems = results.SelectMany(result => result.Items);
        var filtered = AggregatedItemFilter.Apply(allItems, query);

        return new AggregationResponse
        {
            Items = AggregatedItemSorter.Sort(filtered, query),
            Sources = [.. results.Select(result => result.Status)],
        };
    }

    private async Task<SourceResult> FetchFromSourceAsync(
        IExternalApiClient client,
        AggregationQuery query,
        CancellationToken cancellationToken)
    {
        var skipReason = client.GetSkipReason(query);
        if (skipReason is not null)
        {
            return SourceResult.Skipped(client.Name, skipReason);
        }

        var startedAt = Stopwatch.GetTimestamp();

        try
        {
            var items = await client.FetchAsync(query, cancellationToken).ConfigureAwait(false);
            var elapsed = Stopwatch.GetElapsedTime(startedAt);

            LogSourceSucceeded(logger, client.Name, items.Count, (long)elapsed.TotalMilliseconds);
            return SourceResult.Succeeded(client.Name, items, elapsed);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The caller gave up (e.g. closed the connection): stop all work instead of
            // reporting the source as failed.
            throw;
        }
        catch (Exception exception) when (exception is OperationCanceledException or TimeoutException)
        {
            // Our token is not cancelled, so this is a timeout (HttpClient or resilience pipeline),
            // not the caller leaving: a source failure, not a reason to abort the whole request.
            var elapsed = Stopwatch.GetElapsedTime(startedAt);
            LogSourceTimedOut(logger, exception, client.Name, (long)elapsed.TotalMilliseconds);
            return SourceResult.Failed(client.Name, TimeoutMessage, elapsed);
        }
        catch (Exception exception)
        {
            // Catch-all on purpose: isolation means any source failure becomes a status, never a 500.
            var elapsed = Stopwatch.GetElapsedTime(startedAt);
            LogSourceFailed(logger, exception, client.Name, (long)elapsed.TotalMilliseconds);
            return SourceResult.Failed(client.Name, FailureMessage, elapsed);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Source {Source} returned {ItemCount} items in {DurationMs} ms")]
    private static partial void LogSourceSucceeded(ILogger logger, string source, int itemCount, long durationMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Source {Source} timed out after {DurationMs} ms")]
    private static partial void LogSourceTimedOut(ILogger logger, Exception exception, string source, long durationMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Source {Source} failed after {DurationMs} ms")]
    private static partial void LogSourceFailed(ILogger logger, Exception exception, string source, long durationMs);

    // Pairs the items of one source with the status reported to the caller.
    private sealed record SourceResult(IReadOnlyList<AggregatedItem> Items, SourceStatus Status)
    {
        public static SourceResult Succeeded(string source, IReadOnlyList<AggregatedItem> items, TimeSpan elapsed) =>
            new(items, new SourceStatus
            {
                Source = source,
                Outcome = SourceOutcome.Success,
                ItemCount = items.Count,
                DurationMs = (long)elapsed.TotalMilliseconds,
            });

        public static SourceResult Failed(string source, string message, TimeSpan elapsed) =>
            new([], new SourceStatus
            {
                Source = source,
                Outcome = SourceOutcome.Failed,
                DurationMs = (long)elapsed.TotalMilliseconds,
                Message = message,
            });

        public static SourceResult Skipped(string source, string reason) =>
            new([], new SourceStatus { Source = source, Outcome = SourceOutcome.Skipped, Message = reason });
    }
}
