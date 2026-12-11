namespace ApiAggregator.Core.Models;

// Filtered and sorted items from all sources, plus the status of each source.
public sealed record AggregationResponse
{
    public required IReadOnlyList<AggregatedItem> Items { get; init; }

    public required IReadOnlyList<SourceStatus> Sources { get; init; }
}
