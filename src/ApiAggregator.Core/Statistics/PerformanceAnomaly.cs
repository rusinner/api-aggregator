namespace ApiAggregator.Core.Statistics;

// An API whose recent average response time is well above its overall average.
public sealed record PerformanceAnomaly(
    string Api,
    double RecentAverageMs,
    double OverallAverageMs,
    double IncreasePercent,
    int RecentSampleCount);
