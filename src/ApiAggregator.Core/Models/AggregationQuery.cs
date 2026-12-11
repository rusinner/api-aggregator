namespace ApiAggregator.Core.Models;

// Validated, transport-independent parameters of one aggregation request.
public sealed record AggregationQuery
{
    public string? Query { get; init; }

    public string? City { get; init; }

    public string? Category { get; init; }

    public DateTimeOffset? From { get; init; }

    public DateTimeOffset? To { get; init; }

    public SortField SortBy { get; init; } = SortField.Date;

    // Newest first is the most useful default for news-like data.
    public SortOrder Order { get; init; } = SortOrder.Desc;
}
