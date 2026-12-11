using ApiAggregator.Core.Interfaces;
using ApiAggregator.Core.Statistics;
using ApiAggregator.Infrastructure.Monitoring;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace ApiAggregator.Tests.Infrastructure;

// Drives the background loop with a fake clock: each Advance by the interval is one check,
// with no real waiting.
public sealed class PerformanceAnomalyMonitorTests : IAsyncDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    private readonly TimerAwareTimeProvider _time = new(Start);
    private readonly IRequestStatisticsStore _store = Substitute.For<IRequestStatisticsStore>();
    private readonly CapturingLogger<PerformanceAnomalyMonitor> _logger = new();
    private readonly PerformanceAnomalyMonitor _monitor;

    public PerformanceAnomalyMonitorTests()
    {
        var options = Microsoft.Extensions.Options.Options.Create(new AnomalyDetectionOptions { CheckInterval = Interval });
        _monitor = new PerformanceAnomalyMonitor(
            new PerformanceAnomalyDetector(_store, options, _time),
            options,
            _time,
            _logger);
    }

    public async ValueTask DisposeAsync()
    {
        await _monitor.StopAsync(CancellationToken.None);
        _monitor.Dispose();
    }

    [Fact]
    public async Task ExecuteAsync_OnEachInterval_LogsWarningForSlowApi()
    {
        // Arrange: overall 100 ms, last three calls 300 ms.
        GivenGitHubStatistics(overallAverageMs: 100, recentMs: [300, 300, 300]);
        await StartMonitorAsync();

        // Act
        _time.Advance(Interval);
        var first = await _logger.NextEntryAsync(TestContext.Current.CancellationToken);
        _time.Advance(Interval);
        var second = await _logger.NextEntryAsync(TestContext.Current.CancellationToken);

        // Assert
        first.Level.Should().Be(LogLevel.Warning);
        first.Message.Should().Be(
            "Performance anomaly for GitHub: average 300 ms over the last 5 min is 200% above the overall average of 100 ms (3 calls)");
        second.Level.Should().Be(LogLevel.Warning);
    }

    [Fact]
    public async Task ExecuteAsync_FirstCheck_RunsOnlyWhenTheIntervalHasPassed()
    {
        // Arrange
        GivenGitHubStatistics(overallAverageMs: 100, recentMs: [300, 300, 300]);
        await StartMonitorAsync();

        // Act
        _time.Advance(Interval - TimeSpan.FromSeconds(1));
        var checkedEarly = _store.ReceivedCalls().Any();
        _time.Advance(TimeSpan.FromSeconds(1));
        await _logger.NextEntryAsync(TestContext.Current.CancellationToken);

        // Assert
        checkedEarly.Should().BeFalse();
        _store.Received(1).GetSnapshot();
    }

    [Fact]
    public async Task ExecuteAsync_WhenCheckThrows_LogsErrorAndKeepsRunning()
    {
        // Arrange: the first check fails, the next one sees a slow API.
        var slowSnapshot = Snapshot(overallAverageMs: 100);
        _store.GetSnapshot().Returns(
            _ => throw new InvalidOperationException("boom"),
            _ => slowSnapshot);
        _store.GetRecentSamples("GitHub").Returns(Samples([300, 300, 300]));
        await StartMonitorAsync();

        // Act
        _time.Advance(Interval);
        var failure = await _logger.NextEntryAsync(TestContext.Current.CancellationToken);
        _time.Advance(Interval);
        var anomaly = await _logger.NextEntryAsync(TestContext.Current.CancellationToken);

        // Assert
        failure.Level.Should().Be(LogLevel.Error);
        anomaly.Level.Should().Be(LogLevel.Warning);
    }

    // ExecuteAsync runs on a background thread, so the clock may only be advanced once the
    // loop has created its timer; otherwise the first tick would be scheduled late.
    private async Task StartMonitorAsync()
    {
        await _monitor.StartAsync(TestContext.Current.CancellationToken);
        await _time.TimerCreated.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    private void GivenGitHubStatistics(double overallAverageMs, double[] recentMs)
    {
        _store.GetSnapshot().Returns(Snapshot(overallAverageMs));
        _store.GetRecentSamples("GitHub").Returns(Samples(recentMs));
    }

    private static StatisticsSnapshot Snapshot(double overallAverageMs) => new()
    {
        GeneratedAt = Start,
        FastThresholdMs = 100,
        SlowThresholdMs = 200,
        Apis =
        [
            new ApiStatistics
            {
                Api = "GitHub",
                TotalRequests = 100,
                FailedRequests = 0,
                AverageResponseTimeMs = overallAverageMs,
                Fast = new BucketStatistics(0, 0),
                Average = new BucketStatistics(0, 0),
                Slow = new BucketStatistics(0, 0),
            },
        ],
    };

    // Timestamped "now" at the moment of the check: always inside the recent window.
    private static RequestSample[] Samples(double[] milliseconds) =>
        [.. milliseconds.Select(ms => new RequestSample(Start.AddMinutes(10), TimeSpan.FromMilliseconds(ms), Succeeded: true))];

    // Fake clock that also reports when a timer has been created on it.
    private sealed class TimerAwareTimeProvider(DateTimeOffset start) : FakeTimeProvider(start)
    {
        private readonly TaskCompletionSource _timerCreated = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task TimerCreated => _timerCreated.Task;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = base.CreateTimer(callback, state, dueTime, period);
            _timerCreated.TrySetResult();
            return timer;
        }
    }
}
