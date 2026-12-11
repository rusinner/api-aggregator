using ApiAggregator.Core.Interfaces;
using Microsoft.Extensions.Options;

namespace ApiAggregator.Core.Statistics;

// Compares, per API, the average response time of the recent window (from the timestamped
// samples) with the overall average since startup (from the exact counters).
// Kept separate from the background loop so the rule itself is tested without timers.
public sealed class PerformanceAnomalyDetector(
    IRequestStatisticsStore statisticsStore,
    IOptions<AnomalyDetectionOptions> options,
    TimeProvider timeProvider)
{
    private readonly AnomalyDetectionOptions _options = options.Value;

    public IReadOnlyList<PerformanceAnomaly> Detect()
    {
        var windowStart = timeProvider.GetUtcNow() - _options.RecentWindow;
        var anomalies = new List<PerformanceAnomaly>();

        foreach (var api in statisticsStore.GetSnapshot().Apis)
        {
            var anomaly = Check(api, windowStart);
            if (anomaly is not null)
            {
                anomalies.Add(anomaly);
            }
        }

        return anomalies;
    }

    private PerformanceAnomaly? Check(ApiStatistics api, DateTimeOffset windowStart)
    {
        var recent = statisticsStore.GetRecentSamples(api.Api)
            .Where(sample => sample.Timestamp > windowStart)
            .ToList();

        if (recent.Count < _options.MinimumRecentSamples || api.AverageResponseTimeMs <= 0)
        {
            return null;
        }

        var recentAverageMs = recent.Average(sample => sample.Duration.TotalMilliseconds);
        var increasePercent = (recentAverageMs / api.AverageResponseTimeMs - 1) * 100;

        // Strictly greater: exactly at the threshold is still considered normal.
        return increasePercent > _options.ThresholdPercent
            ? new PerformanceAnomaly(
                api.Api,
                Math.Round(recentAverageMs, 2),
                api.AverageResponseTimeMs,
                Math.Round(increasePercent, 1),
                recent.Count)
            : null;
    }
}
