using ApiAggregator.Core.Models;

namespace ApiAggregator.Core.Interfaces;

// Contract for one external data source. Adding a new API means one implementation
// of this interface plus one DI registration; the aggregation logic does not change.
public interface IExternalApiClient
{
    string Name { get; }

    // Returns null when the source can serve the request, otherwise why it is not called
    // (e.g. no city for weather, API key not configured). Skipped is reported apart from failed.
    string? GetSkipReason(AggregationQuery query);

    Task<IReadOnlyList<AggregatedItem>> FetchAsync(AggregationQuery query, CancellationToken cancellationToken);
}
