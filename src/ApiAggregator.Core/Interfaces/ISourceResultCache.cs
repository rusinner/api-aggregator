using ApiAggregator.Core.Models;

namespace ApiAggregator.Core.Interfaces;

// Per-source cache of successful results. One stored result serves two purposes:
// while fresh it replaces the external call; once older, but still within the stale window,
// it is the fallback when the external call fails.
public interface ISourceResultCache
{
    // Null when there is no result younger than the fresh TTL.
    CachedSourceResult? GetFresh(string source, AggregationQuery query);

    // Null when there is no result younger than the (longer) stale TTL.
    CachedSourceResult? GetLastKnownGood(string source, AggregationQuery query);

    void Store(string source, AggregationQuery query, IReadOnlyList<AggregatedItem> items);
}
