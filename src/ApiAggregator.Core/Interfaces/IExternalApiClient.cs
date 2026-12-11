using ApiAggregator.Core.Models;

namespace ApiAggregator.Core.Interfaces;

// Contract for one external data source. Adding a new API means one implementation
// of this interface plus one DI registration; the aggregation logic does not change.
public interface IExternalApiClient
{
    string Name { get; }

    // Lets a source opt out when the request lacks what it needs (e.g. weather without a city),
    // so it is reported as skipped instead of failed.
    bool CanHandle(AggregationQuery query);

    Task<IReadOnlyList<AggregatedItem>> FetchAsync(AggregationQuery query, CancellationToken cancellationToken);
}
