namespace ApiAggregator.Core.Statistics;

// Number of calls that fell into one performance bucket and their average duration.
public sealed record BucketStatistics(long Requests, double AverageResponseTimeMs);
