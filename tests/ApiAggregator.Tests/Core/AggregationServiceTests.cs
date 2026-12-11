using ApiAggregator.Core.Interfaces;
using ApiAggregator.Core.Models;
using ApiAggregator.Core.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace ApiAggregator.Tests.Core;

public sealed class AggregationServiceTests
{
    private static readonly AggregationQuery AnyQuery = new() { Query = "dotnet" };

    // Upper bound used only when a test is about to fail; passing tests never wait on it.
    private static readonly TimeSpan FailSafeTimeout = TimeSpan.FromSeconds(10);

    private static readonly DateTimeOffset CachedAt = new(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);

    private readonly ISourceResultCache _cache = Substitute.For<ISourceResultCache>();

    [Fact]
    public async Task AggregateAsync_WhenAllSourcesSucceed_ReturnsItemsAndSuccessStatusForEach()
    {
        // Arrange
        var service = CreateService(
            FakeApiClient.Returning("News", TestItems.Create("n1", source: "News"), TestItems.Create("n2", source: "News")),
            FakeApiClient.Returning("GitHub", TestItems.Create("g1", source: "GitHub")));

        // Act
        var response = await service.AggregateAsync(AnyQuery, TestContext.Current.CancellationToken);

        // Assert
        response.Items.Select(item => item.Title).Should().BeEquivalentTo("n1", "n2", "g1");
        response.Sources.Should().SatisfyRespectively(
            news =>
            {
                news.Source.Should().Be("News");
                news.Outcome.Should().Be(SourceOutcome.Success);
                news.ItemCount.Should().Be(2);
                news.Message.Should().BeNull();
            },
            github =>
            {
                github.Source.Should().Be("GitHub");
                github.Outcome.Should().Be(SourceOutcome.Success);
                github.ItemCount.Should().Be(1);
            });
    }

    [Fact]
    public async Task AggregateAsync_WhenOneSourceThrows_ReturnsOtherSourcesAndMarksItFailed()
    {
        // Arrange
        var service = CreateService(
            FakeApiClient.Returning("News", TestItems.Create("n1", source: "News")),
            FakeApiClient.Throwing("GitHub", new HttpRequestException("connection refused to internal-host:8080")));

        // Act
        var response = await service.AggregateAsync(AnyQuery, TestContext.Current.CancellationToken);

        // Assert
        response.Items.Select(item => item.Title).Should().Equal("n1");
        var failed = response.Sources.Single(status => status.Source == "GitHub");
        failed.Outcome.Should().Be(SourceOutcome.Failed);
        failed.ItemCount.Should().Be(0);
        failed.Message.Should().Be("The source request failed.");
    }

    [Fact]
    public async Task AggregateAsync_WhenSourceThrowsSynchronously_IsolatesTheFailure()
    {
        // Arrange
        var throwsBeforeReturningTask = new FakeApiClient(
            "Broken",
            (_, _) => throw new InvalidOperationException("bug in client"));
        var service = CreateService(
            throwsBeforeReturningTask,
            FakeApiClient.Returning("News", TestItems.Create("n1", source: "News")));

        // Act
        var response = await service.AggregateAsync(AnyQuery, TestContext.Current.CancellationToken);

        // Assert
        response.Items.Select(item => item.Title).Should().Equal("n1");
        response.Sources.Single(status => status.Source == "Broken").Outcome.Should().Be(SourceOutcome.Failed);
    }

    [Fact]
    public async Task AggregateAsync_WhenSourceTimesOut_MarksItFailedWithTimeoutError()
    {
        // Arrange: this is exactly what HttpClient throws when its Timeout elapses.
        var httpTimeout = new TaskCanceledException(
            "The request was canceled due to the configured HttpClient.Timeout of 5 seconds elapsing.",
            new TimeoutException());
        var service = CreateService(
            FakeApiClient.Throwing("Weather", httpTimeout),
            FakeApiClient.Returning("News", TestItems.Create("n1", source: "News")));

        // Act
        var response = await service.AggregateAsync(AnyQuery, TestContext.Current.CancellationToken);

        // Assert
        response.Items.Select(item => item.Title).Should().Equal("n1");
        var timedOut = response.Sources.Single(status => status.Source == "Weather");
        timedOut.Outcome.Should().Be(SourceOutcome.Failed);
        timedOut.Message.Should().Be("The source did not respond in time.");
    }

    [Fact]
    public async Task AggregateAsync_WhenResiliencePipelineTimesOut_MarksItFailedWithTimeoutError()
    {
        // Arrange: the infrastructure translates Polly's timeout into the BCL TimeoutException.
        var service = CreateService(FakeApiClient.Throwing("Weather", new TimeoutException("pipeline timeout")));

        // Act
        var response = await service.AggregateAsync(AnyQuery, TestContext.Current.CancellationToken);

        // Assert
        var timedOut = response.Sources.Single();
        timedOut.Outcome.Should().Be(SourceOutcome.Failed);
        timedOut.Message.Should().Be("The source did not respond in time.");
    }

    [Fact]
    public async Task AggregateAsync_WhenCallerCancels_PropagatesCancellation()
    {
        // Arrange
        var fetchStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var waitsUntilCancelled = new FakeApiClient("Slow", async (_, ct) =>
        {
            fetchStarted.SetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return [];
        });
        var service = CreateService(waitsUntilCancelled);
        using var callerCancellation = new CancellationTokenSource();

        // Act
        var aggregation = service.AggregateAsync(AnyQuery, callerCancellation.Token);
        await fetchStarted.Task.WaitAsync(FailSafeTimeout, TestContext.Current.CancellationToken);
        await callerCancellation.CancelAsync();

        // Assert
        await FluentActions.Awaiting(() => aggregation).Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task AggregateAsync_WithSeveralSources_StartsAllBeforeAnyCompletes()
    {
        // Arrange: every fetch blocks until released, so a sequential implementation would
        // never start the second source and allStarted would never complete.
        const int sourceCount = 3;
        var startedCount = 0;
        var allStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var clients = Enumerable.Range(1, sourceCount)
            .Select(index => new FakeApiClient($"Source{index}", async (_, ct) =>
            {
                if (Interlocked.Increment(ref startedCount) == sourceCount)
                {
                    allStarted.SetResult();
                }

                await release.Task.WaitAsync(ct);
                return [TestItems.Create($"item{index}", source: $"Source{index}")];
            }))
            .ToArray<IExternalApiClient>();
        var service = CreateService(clients);

        // Act
        var aggregation = service.AggregateAsync(AnyQuery, TestContext.Current.CancellationToken);
        await allStarted.Task.WaitAsync(FailSafeTimeout, TestContext.Current.CancellationToken);
        var completedBeforeRelease = aggregation.IsCompleted;
        release.SetResult();
        var response = await aggregation;

        // Assert
        completedBeforeRelease.Should().BeFalse();
        response.Sources.Should().HaveCount(sourceCount)
            .And.OnlyContain(status => status.Outcome == SourceOutcome.Success);
    }

    [Fact]
    public async Task AggregateAsync_WhenSourceReportsSkipReason_MarksItSkippedWithReasonWithoutCallingIt()
    {
        // Arrange
        var weather = new FakeApiClient(
            "Weather",
            (_, _) => Task.FromResult<IReadOnlyList<AggregatedItem>>([TestItems.Create("w1")]),
            skipReason: "Requires the 'city' parameter.");
        var service = CreateService(weather, FakeApiClient.Returning("News", TestItems.Create("n1", source: "News")));

        // Act
        var response = await service.AggregateAsync(AnyQuery, TestContext.Current.CancellationToken);

        // Assert
        weather.CallCount.Should().Be(0);
        var skipped = response.Sources.Single(status => status.Source == "Weather");
        skipped.Outcome.Should().Be(SourceOutcome.Skipped);
        skipped.Message.Should().Be("Requires the 'city' parameter.");
        response.Items.Select(item => item.Title).Should().Equal("n1");
    }

    [Fact]
    public async Task AggregateAsync_WithFilterAndSort_AppliesThemAcrossAllSources()
    {
        // Arrange
        var service = CreateService(
            FakeApiClient.Returning(
                "News",
                TestItems.Create("news-old", source: "News", date: TestItems.Day(1), category: "tech"),
                TestItems.Create("news-sport", source: "News", date: TestItems.Day(4), category: "sport")),
            FakeApiClient.Returning(
                "GitHub",
                TestItems.Create("repo-new", source: "GitHub", date: TestItems.Day(3), category: "tech")));
        var query = new AggregationQuery { Query = "x", Category = "tech", SortBy = SortField.Date, Order = SortOrder.Desc };

        // Act
        var response = await service.AggregateAsync(query, TestContext.Current.CancellationToken);

        // Assert
        response.Items.Select(item => item.Title).Should().Equal("repo-new", "news-old");
        response.Sources.Single(status => status.Source == "News").ItemCount.Should().Be(2);
    }

    [Fact]
    public async Task AggregateAsync_WhenFreshCacheHit_ReturnsCachedItemsWithoutCallingSource()
    {
        // Arrange
        var news = FakeApiClient.Returning("News", TestItems.Create("live", source: "News"));
        _cache.GetFresh("News", AnyQuery).Returns(new CachedSourceResult([TestItems.Create("cached", source: "News")], CachedAt));
        var service = CreateService(news);

        // Act
        var response = await service.AggregateAsync(AnyQuery, TestContext.Current.CancellationToken);

        // Assert
        news.CallCount.Should().Be(0);
        response.Items.Select(item => item.Title).Should().Equal("cached");
        var status = response.Sources.Single();
        status.Outcome.Should().Be(SourceOutcome.FromCache);
        status.CachedAt.Should().Be(CachedAt);
        status.ItemCount.Should().Be(1);
    }

    [Fact]
    public async Task AggregateAsync_WhenCacheMissAndCallSucceeds_StoresResultInCache()
    {
        // Arrange
        AggregatedItem[] liveItems = [TestItems.Create("live", source: "News")];
        var service = CreateService(FakeApiClient.Returning("News", liveItems));

        // Act
        var response = await service.AggregateAsync(AnyQuery, TestContext.Current.CancellationToken);

        // Assert
        response.Sources.Single().Outcome.Should().Be(SourceOutcome.Success);
        response.Sources.Single().CachedAt.Should().BeNull();
        _cache.Received(1).Store("News", AnyQuery, Arg.Is<IReadOnlyList<AggregatedItem>>(items => items.SequenceEqual(liveItems)));
    }

    [Fact]
    public async Task AggregateAsync_WhenCallFailsAndLastKnownGoodExists_ServesStaleData()
    {
        // Arrange
        _cache.GetLastKnownGood("News", AnyQuery).Returns(new CachedSourceResult([TestItems.Create("old", source: "News")], CachedAt));
        var service = CreateService(FakeApiClient.Throwing("News", new HttpRequestException("boom")));

        // Act
        var response = await service.AggregateAsync(AnyQuery, TestContext.Current.CancellationToken);

        // Assert
        response.Items.Select(item => item.Title).Should().Equal("old");
        var status = response.Sources.Single();
        status.Outcome.Should().Be(SourceOutcome.Stale);
        status.Message.Should().Be("The source request failed.");
        status.CachedAt.Should().Be(CachedAt);
        status.ItemCount.Should().Be(1);
    }

    [Fact]
    public async Task AggregateAsync_WhenCallTimesOutAndLastKnownGoodExists_ServesStaleDataWithTimeoutMessage()
    {
        // Arrange
        _cache.GetLastKnownGood("News", AnyQuery).Returns(new CachedSourceResult([TestItems.Create("old", source: "News")], CachedAt));
        var service = CreateService(FakeApiClient.Throwing("News", new TimeoutException()));

        // Act
        var response = await service.AggregateAsync(AnyQuery, TestContext.Current.CancellationToken);

        // Assert
        var status = response.Sources.Single();
        status.Outcome.Should().Be(SourceOutcome.Stale);
        status.Message.Should().Be("The source did not respond in time.");
    }

    [Fact]
    public async Task AggregateAsync_WhenCallFailsWithoutLastKnownGood_ReportsFailedAndStoresNothing()
    {
        // Arrange
        var service = CreateService(FakeApiClient.Throwing("News", new HttpRequestException("boom")));

        // Act
        var response = await service.AggregateAsync(AnyQuery, TestContext.Current.CancellationToken);

        // Assert
        response.Sources.Single().Outcome.Should().Be(SourceOutcome.Failed);
        response.Sources.Single().CachedAt.Should().BeNull();
        _cache.DidNotReceive().Store(Arg.Any<string>(), Arg.Any<AggregationQuery>(), Arg.Any<IReadOnlyList<AggregatedItem>>());
    }

    [Fact]
    public async Task AggregateAsync_WhenCallerCancels_DoesNotFallBackToStaleData()
    {
        // Arrange
        _cache.GetLastKnownGood("Slow", AnyQuery).Returns(new CachedSourceResult([TestItems.Create("old")], CachedAt));
        var fetchStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var service = CreateService(new FakeApiClient("Slow", async (_, ct) =>
        {
            fetchStarted.SetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return [];
        }));
        using var callerCancellation = new CancellationTokenSource();

        // Act
        var aggregation = service.AggregateAsync(AnyQuery, callerCancellation.Token);
        await fetchStarted.Task.WaitAsync(FailSafeTimeout, TestContext.Current.CancellationToken);
        await callerCancellation.CancelAsync();

        // Assert
        await FluentActions.Awaiting(() => aggregation).Should().ThrowAsync<OperationCanceledException>();
        _cache.DidNotReceive().GetLastKnownGood(Arg.Any<string>(), Arg.Any<AggregationQuery>());
    }

    [Fact]
    public async Task AggregateAsync_WhenSourceIsSkipped_DoesNotTouchTheCache()
    {
        // Arrange
        var service = CreateService(new FakeApiClient(
            "Weather",
            (_, _) => Task.FromResult<IReadOnlyList<AggregatedItem>>([]),
            skipReason: "Requires the 'city' parameter."));

        // Act
        await service.AggregateAsync(AnyQuery, TestContext.Current.CancellationToken);

        // Assert
        _cache.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task AggregateAsync_WithNoSources_ReturnsEmptyResponse()
    {
        // Arrange
        var service = CreateService();

        // Act
        var response = await service.AggregateAsync(AnyQuery, TestContext.Current.CancellationToken);

        // Assert
        response.Items.Should().BeEmpty();
        response.Sources.Should().BeEmpty();
    }

    // A substitute cache misses by default (returns null), so tests without cache setup
    // exercise the live-call path.
    private AggregationService CreateService(params IExternalApiClient[] clients) =>
        new(clients, _cache, NullLogger<AggregationService>.Instance);
}
