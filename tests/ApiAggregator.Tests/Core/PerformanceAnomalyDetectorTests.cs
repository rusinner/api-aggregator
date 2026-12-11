using ApiAggregator.Core.Statistics;
using Microsoft.Extensions.Time.Testing;

namespace ApiAggregator.Tests.Core;

// Uses the real statistics store and a fake clock, so sample timestamps and the detection
// window are fully controlled.
public sealed class PerformanceAnomalyDetectorTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero));
    private readonly RequestStatisticsStore _store;
    private readonly PerformanceAnomalyDetector _detector;

    public PerformanceAnomalyDetectorTests()
    {
        _store = new RequestStatisticsStore(
            Microsoft.Extensions.Options.Options.Create(new StatisticsOptions()),
            _time);
        _detector = new PerformanceAnomalyDetector(
            _store,
            Microsoft.Extensions.Options.Options.Create(new AnomalyDetectionOptions
            {
                RecentWindow = TimeSpan.FromMinutes(5),
                ThresholdPercent = 50,
                MinimumRecentSamples = 3,
            }),
            _time);
    }

    [Fact]
    public void Detect_WhenRecentAverageIsWellAboveOverall_ReportsAnomalyWithFigures()
    {
        // Arrange: 12 old calls at 100 ms, then 3 recent calls at 400 ms.
        // Overall = (1200 + 1200) / 15 = 160 ms; recent = 400 ms, i.e. 150% higher.
        Record("GitHub", count: 12, milliseconds: 100);
        _time.Advance(TimeSpan.FromMinutes(10));
        Record("GitHub", count: 3, milliseconds: 400);

        // Act
        var anomalies = _detector.Detect();

        // Assert
        anomalies.Should().ContainSingle().Which.Should().Be(
            new PerformanceAnomaly("GitHub", RecentAverageMs: 400, OverallAverageMs: 160, IncreasePercent: 150, RecentSampleCount: 3));
    }

    [Fact]
    public void Detect_WhenRecentAverageIsExactlyAtThreshold_ReportsNothing()
    {
        // Arrange: overall = (3x100 + 3x300) / 6 = 200 ms; recent = 300 ms, i.e. exactly 50% higher.
        Record("GitHub", count: 3, milliseconds: 100);
        _time.Advance(TimeSpan.FromMinutes(10));
        Record("GitHub", count: 3, milliseconds: 300);

        // Act
        var anomalies = _detector.Detect();

        // Assert
        anomalies.Should().BeEmpty();
    }

    [Fact]
    public void Detect_WhenRecentCallsAreAsFastAsUsual_ReportsNothing()
    {
        // Arrange
        Record("GitHub", count: 10, milliseconds: 100);
        _time.Advance(TimeSpan.FromMinutes(1));
        Record("GitHub", count: 5, milliseconds: 120);

        // Act
        var anomalies = _detector.Detect();

        // Assert
        anomalies.Should().BeEmpty();
    }

    [Fact]
    public void Detect_WhenSlowCallsAreExactlyWindowOld_IgnoresThem()
    {
        // Arrange: a slow burst that is exactly 5 minutes old at check time.
        // Counted in the window it would make the recent average 600 ms (an anomaly against
        // the overall 242.86 ms); outside it, the recent average is 100 ms.
        Record("GitHub", count: 20, milliseconds: 100);
        _time.Advance(TimeSpan.FromMinutes(1));
        Record("GitHub", count: 5, milliseconds: 900);
        _time.Advance(TimeSpan.FromMinutes(5));
        Record("GitHub", count: 3, milliseconds: 100);

        // Act
        var anomalies = _detector.Detect();

        // Assert
        anomalies.Should().BeEmpty();
    }

    [Fact]
    public void Detect_WithFewerRecentCallsThanMinimum_ReportsNothing()
    {
        // Arrange: two very slow recent calls are not enough evidence.
        Record("GitHub", count: 10, milliseconds: 100);
        _time.Advance(TimeSpan.FromMinutes(10));
        Record("GitHub", count: 2, milliseconds: 2_000);

        // Act
        var anomalies = _detector.Detect();

        // Assert
        anomalies.Should().BeEmpty();
    }

    [Fact]
    public void Detect_WithSeveralApis_ReportsOnlyTheSlowOne()
    {
        // Arrange
        Record("GitHub", count: 10, milliseconds: 100);
        Record("NewsAPI", count: 10, milliseconds: 100);
        _time.Advance(TimeSpan.FromMinutes(10));
        Record("GitHub", count: 3, milliseconds: 100);
        Record("NewsAPI", count: 3, milliseconds: 600);

        // Act
        var anomalies = _detector.Detect();

        // Assert
        anomalies.Select(anomaly => anomaly.Api).Should().Equal("NewsAPI");
    }

    [Fact]
    public void Detect_BeforeAnyCall_ReportsNothing()
    {
        // Act
        var anomalies = _detector.Detect();

        // Assert
        anomalies.Should().BeEmpty();
    }

    private void Record(string api, int count, double milliseconds)
    {
        for (var call = 0; call < count; call++)
        {
            _store.Record(api, TimeSpan.FromMilliseconds(milliseconds), succeeded: true);
        }
    }
}
