namespace ApiAggregator.Core.Statistics;

// Statistics for one external API. All values come from one consistent snapshot of its counters.
public sealed record ApiStatistics
{
    public required string Api { get; init; }

    public required long TotalRequests { get; init; }

    // Failed calls still count in totals and buckets: a fast 500 is a real call that took time.
    public required long FailedRequests { get; init; }

    public required double AverageResponseTimeMs { get; init; }

    public required BucketStatistics Fast { get; init; }

    public required BucketStatistics Average { get; init; }

    public required BucketStatistics Slow { get; init; }
}
