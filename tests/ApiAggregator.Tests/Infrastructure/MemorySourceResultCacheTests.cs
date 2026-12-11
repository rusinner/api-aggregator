using ApiAggregator.Core.Models;
using ApiAggregator.Infrastructure.Caching;
using ApiAggregator.Infrastructure.Options;
using Microsoft.Extensions.Time.Testing;

namespace ApiAggregator.Tests.Infrastructure;

public sealed class MemorySourceResultCacheTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);
    private static readonly AggregationQuery Query = new() { Query = "dotnet", City = "Athens" };
    private static readonly AggregatedItem[] Items = [new() { Source = "News", Title = "item" }];

    private readonly FakeTimeProvider _time = new(Start);
    private readonly MemorySourceResultCache _cache;

    public MemorySourceResultCacheTests() =>
        _cache = new MemorySourceResultCache(
            Microsoft.Extensions.Options.Options.Create(new CacheOptions
            {
                FreshTtl = TimeSpan.FromMinutes(5),
                StaleTtl = TimeSpan.FromHours(1),
            }),
            _time);

    public void Dispose() => _cache.Dispose();

    [Fact]
    public void GetFresh_WithinFreshTtl_ReturnsStoredItemsAndTimestamp()
    {
        // Arrange
        _cache.Store("News", Query, Items);
        _time.Advance(TimeSpan.FromMinutes(4));

        // Act
        var fresh = _cache.GetFresh("News", Query);

        // Assert
        fresh.Should().NotBeNull();
        fresh!.Items.Should().Equal(Items);
        fresh.CachedAt.Should().Be(Start);
    }

    [Fact]
    public void GetFresh_AfterFreshTtl_ReturnsNullButLastKnownGoodRemains()
    {
        // Arrange
        _cache.Store("News", Query, Items);
        _time.Advance(TimeSpan.FromMinutes(5));

        // Act
        var fresh = _cache.GetFresh("News", Query);
        var lastKnownGood = _cache.GetLastKnownGood("News", Query);

        // Assert
        fresh.Should().BeNull();
        lastKnownGood.Should().NotBeNull();
        lastKnownGood!.CachedAt.Should().Be(Start);
    }

    [Fact]
    public void GetLastKnownGood_AfterStaleTtl_ReturnsNull()
    {
        // Arrange
        _cache.Store("News", Query, Items);
        _time.Advance(TimeSpan.FromHours(1));

        // Act
        var lastKnownGood = _cache.GetLastKnownGood("News", Query);

        // Assert
        lastKnownGood.Should().BeNull();
    }

    [Fact]
    public void Store_AgainForSameKey_ReplacesEntryAndRestartsItsAge()
    {
        // Arrange
        _cache.Store("News", Query, Items);
        _time.Advance(TimeSpan.FromMinutes(10));
        AggregatedItem[] newer = [new() { Source = "News", Title = "newer" }];

        // Act
        _cache.Store("News", Query, newer);
        var fresh = _cache.GetFresh("News", Query);

        // Assert
        fresh!.Items.Should().Equal(newer);
        fresh.CachedAt.Should().Be(Start.AddMinutes(10));
    }

    [Fact]
    public void GetFresh_ForOtherSourceWithSameParameters_ReturnsNull()
    {
        // Arrange
        _cache.Store("News", Query, Items);

        // Act
        var fresh = _cache.GetFresh("GitHub", Query);

        // Assert
        fresh.Should().BeNull();
    }

    [Fact]
    public void GetFresh_WithEquivalentButDifferentlyWrittenParameters_HitsSameEntry()
    {
        // Arrange
        _cache.Store("News", Query, Items);
        var sameMeaning = new AggregationQuery
        {
            Query = "  DotNet ",
            City = "ATHENS",
            Category = "news",
            SortBy = SortField.Title,
            Order = SortOrder.Asc,
        };

        // Act
        var fresh = _cache.GetFresh("News", sameMeaning);

        // Assert
        fresh.Should().NotBeNull();
    }
}
