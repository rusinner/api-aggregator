using ApiAggregator.Core.Statistics;
using Microsoft.Extensions.Time.Testing;

namespace ApiAggregator.Tests.Core;

public sealed class RequestStatisticsStoreTests
{
    private static readonly string[] Apis = ["GitHub", "NewsAPI", "OpenWeatherMap"];
    private static readonly TimeSpan FastCall = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan AverageCall = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan SlowCall = TimeSpan.FromMilliseconds(250);

    [Fact]
    public async Task Record_FromManyConcurrentTasks_KeepsExactCountsAndAverages()
    {
        // Arrange: 40 tasks x 600 calls per API, all released at once to maximise contention.
        // Per task and API: 300 fast, 200 average, 100 slow; every 12th call fails (50 per task).
        const int taskCount = 40;
        var store = CreateStore();
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var writers = Enumerable.Range(0, taskCount).Select(_ => Task.Run(async () =>
        {
            await start.Task;
            for (var call = 0; call < 600; call++)
            {
                var duration = call < 300 ? FastCall : call < 500 ? AverageCall : SlowCall;
                foreach (var api in Apis)
                {
                    store.Record(api, duration, succeeded: call % 12 != 0);
                }
            }
        })).ToArray();

        // Act
        start.SetResult();
        await Task.WhenAll(writers);
        var snapshot = store.GetSnapshot();

        // Assert: 40 x 600 = 24,000 calls per API; overall average = (12,000x50 + 8,000x150 + 4,000x250) / 24,000.
        snapshot.Apis.Select(api => api.Api).Should().Equal(Apis);
        snapshot.Apis.Should().AllSatisfy(api =>
        {
            api.TotalRequests.Should().Be(24_000);
            api.FailedRequests.Should().Be(2_000);
            api.AverageResponseTimeMs.Should().Be(116.67);
            api.Fast.Should().Be(new BucketStatistics(12_000, 50));
            api.Average.Should().Be(new BucketStatistics(8_000, 150));
            api.Slow.Should().Be(new BucketStatistics(4_000, 250));
        });
    }

    [Fact]
    public async Task GetSnapshot_WhileWritersRun_AlwaysReturnsInternallyConsistentCounters()
    {
        // Arrange: writers alternate fast (50 ms) and slow (250 ms) calls on one API.
        var store = CreateStore();
        using var stopWriters = new CancellationTokenSource();
        var writers = Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            var call = 0;
            while (!stopWriters.IsCancellationRequested)
            {
                store.Record("GitHub", call++ % 2 == 0 ? FastCall : SlowCall, succeeded: true);
            }
        })).ToArray();

        // Act: read many snapshots while the counters are changing underneath.
        var inconsistentSnapshots = new List<ApiStatistics>();
        for (var read = 0; read < 2_000; read++)
        {
            var api = store.GetSnapshot().Apis.SingleOrDefault();
            if (api is not null && !IsConsistent(api))
            {
                inconsistentSnapshots.Add(api);
            }
        }

        await stopWriters.CancelAsync();
        await Task.WhenAll(writers);

        // Assert
        inconsistentSnapshots.Should().BeEmpty();
    }

    [Theory]
    [InlineData(99.9, "fast")]
    [InlineData(100, "average")]
    [InlineData(200, "average")]
    [InlineData(200.1, "slow")]
    public void Record_AtBucketBoundaries_UsesConfiguredThresholds(double milliseconds, string expectedBucket)
    {
        // Arrange
        var store = CreateStore();

        // Act
        store.Record("GitHub", TimeSpan.FromMilliseconds(milliseconds), succeeded: true);
        var api = store.GetSnapshot().Apis.Single();

        // Assert
        var counts = new Dictionary<string, long>
        {
            ["fast"] = api.Fast.Requests,
            ["average"] = api.Average.Requests,
            ["slow"] = api.Slow.Requests,
        };
        counts.Should().ContainSingle(pair => pair.Value == 1).Which.Key.Should().Be(expectedBucket);
    }

    [Fact]
    public void GetSnapshot_ReportsThresholdsAndGenerationTime()
    {
        // Arrange
        var now = new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
        var store = CreateStore(new FakeTimeProvider(now), fastThresholdMs: 80, slowThresholdMs: 300);

        // Act
        var snapshot = store.GetSnapshot();

        // Assert
        snapshot.GeneratedAt.Should().Be(now);
        snapshot.FastThresholdMs.Should().Be(80);
        snapshot.SlowThresholdMs.Should().Be(300);
        snapshot.Apis.Should().BeEmpty();
    }

    [Fact]
    public void GetRecentSamples_AfterMoreCallsThanLimit_KeepsNewestInOrder()
    {
        // Arrange
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero));
        var store = CreateStore(time, maxSamples: 5);

        // Act
        for (var call = 1; call <= 8; call++)
        {
            store.Record("GitHub", TimeSpan.FromMilliseconds(call), succeeded: call != 8);
            time.Advance(TimeSpan.FromSeconds(1));
        }

        var samples = store.GetRecentSamples("GitHub");

        // Assert
        samples.Select(sample => sample.Duration.TotalMilliseconds).Should().Equal(4, 5, 6, 7, 8);
        samples[0].Timestamp.Should().Be(new DateTimeOffset(2026, 12, 11, 12, 0, 3, TimeSpan.Zero));
        samples[^1].Succeeded.Should().BeFalse();
        store.GetSnapshot().Apis.Single().TotalRequests.Should().Be(8);
    }

    [Fact]
    public async Task GetRecentSamples_AfterConcurrentWrites_StaysWithinLimit()
    {
        // Arrange
        const int maxSamples = 100;
        var store = CreateStore(maxSamples: maxSamples);

        // Act
        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() =>
        {
            for (var call = 0; call < 500; call++)
            {
                store.Record("GitHub", FastCall, succeeded: true);
            }
        })));

        // Assert
        store.GetRecentSamples("GitHub").Count.Should().BeInRange(1, maxSamples);
        store.GetSnapshot().Apis.Single().TotalRequests.Should().Be(10_000);
    }

    [Fact]
    public void GetRecentSamples_ForUnknownApi_ReturnsEmpty()
    {
        // Arrange
        var store = CreateStore();

        // Act
        var samples = store.GetRecentSamples("Unknown");

        // Assert
        samples.Should().BeEmpty();
    }

    // Holds only if all counters were read from the same state: buckets add up to the total,
    // and the overall average matches the fast/slow mix that was actually counted.
    private static bool IsConsistent(ApiStatistics api)
    {
        var bucketTotal = api.Fast.Requests + api.Average.Requests + api.Slow.Requests;
        var expectedAverage = Math.Round(
            ((api.Fast.Requests * FastCall.TotalMilliseconds) + (api.Slow.Requests * SlowCall.TotalMilliseconds)) / api.TotalRequests,
            2);

        return bucketTotal == api.TotalRequests && api.AverageResponseTimeMs == expectedAverage;
    }

    private static RequestStatisticsStore CreateStore(
        TimeProvider? time = null,
        int fastThresholdMs = 100,
        int slowThresholdMs = 200,
        int maxSamples = 1_000) =>
        new(
            Microsoft.Extensions.Options.Options.Create(new StatisticsOptions
            {
                FastThresholdMs = fastThresholdMs,
                SlowThresholdMs = slowThresholdMs,
                MaxSamplesPerApi = maxSamples,
            }),
            time ?? TimeProvider.System);
}
