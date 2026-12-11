using ApiAggregator.Core.Statistics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ApiAggregator.Infrastructure.Monitoring;

// Runs the anomaly check on a fixed interval for the lifetime of the app and logs a warning
// for every API whose recent response times are well above its overall average.
public sealed partial class PerformanceAnomalyMonitor(
    PerformanceAnomalyDetector detector,
    IOptions<AnomalyDetectionOptions> options,
    TimeProvider timeProvider,
    ILogger<PerformanceAnomalyMonitor> logger) : BackgroundService
{
    private readonly AnomalyDetectionOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // PeriodicTimer on TimeProvider: ticks do not drift or overlap, and tests drive the
        // schedule with a fake clock instead of waiting real minutes.
        using var timer = new PeriodicTimer(_options.CheckInterval, timeProvider);

        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            RunCheck();
        }
    }

    private void RunCheck()
    {
        try
        {
            foreach (var anomaly in detector.Detect())
            {
                LogAnomaly(
                    logger,
                    anomaly.Api,
                    anomaly.RecentAverageMs,
                    anomaly.IncreasePercent,
                    anomaly.OverallAverageMs,
                    anomaly.RecentSampleCount,
                    _options.RecentWindow.TotalMinutes);
            }
        }
        catch (Exception exception)
        {
            // Catch-all on purpose: an unhandled exception in a BackgroundService stops the
            // whole host, and a failed monitoring check must never take the API down.
            LogCheckFailed(logger, exception);
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Performance anomaly for {Api}: average {RecentAverageMs} ms over the last {WindowMinutes} min is " +
                  "{IncreasePercent}% above the overall average of {OverallAverageMs} ms ({SampleCount} calls)")]
    private static partial void LogAnomaly(
        ILogger logger,
        string api,
        double recentAverageMs,
        double increasePercent,
        double overallAverageMs,
        int sampleCount,
        double windowMinutes);

    [LoggerMessage(Level = LogLevel.Error, Message = "Performance anomaly check failed")]
    private static partial void LogCheckFailed(ILogger logger, Exception exception);
}
