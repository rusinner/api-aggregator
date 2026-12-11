namespace ApiAggregator.Core.Statistics;

// Point-in-time view of all request statistics, including the bucket thresholds in use
// so the numbers can be read without knowing the configuration.
public sealed record StatisticsSnapshot
{
    public required DateTimeOffset GeneratedAt { get; init; }

    public required int FastThresholdMs { get; init; }

    public required int SlowThresholdMs { get; init; }

    public required IReadOnlyList<ApiStatistics> Apis { get; init; }
}
