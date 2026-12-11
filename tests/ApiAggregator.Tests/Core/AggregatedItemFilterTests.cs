using ApiAggregator.Core.Models;
using ApiAggregator.Core.Services;

namespace ApiAggregator.Tests.Core;

public sealed class AggregatedItemFilterTests
{
    [Fact]
    public void Apply_WithoutFilters_ReturnsAllItems()
    {
        // Arrange
        AggregatedItem[] items = [TestItems.Create("A"), TestItems.Create("B", date: TestItems.Day(1))];

        // Act
        var result = AggregatedItemFilter.Apply(items, new AggregationQuery());

        // Assert
        result.Select(item => item.Title).Should().Equal("A", "B");
    }

    [Fact]
    public void Apply_WithCategory_MatchesCaseInsensitivelyAndIgnoresSurroundingSpaces()
    {
        // Arrange
        AggregatedItem[] items =
        [
            TestItems.Create("News", category: "News"),
            TestItems.Create("Weather", category: "Weather"),
            TestItems.Create("Uncategorized"),
        ];

        // Act
        var result = AggregatedItemFilter.Apply(items, new AggregationQuery { Category = "  nEWs " });

        // Assert
        result.Select(item => item.Title).Should().Equal("News");
    }

    [Fact]
    public void Apply_WithFrom_KeepsItemsOnOrAfterFromAndDropsUndated()
    {
        // Arrange
        AggregatedItem[] items =
        [
            TestItems.Create("Before", date: TestItems.Day(1)),
            TestItems.Create("Exactly", date: TestItems.Day(2)),
            TestItems.Create("After", date: TestItems.Day(3)),
            TestItems.Create("Undated"),
        ];

        // Act
        var result = AggregatedItemFilter.Apply(items, new AggregationQuery { From = TestItems.Day(2) });

        // Assert
        result.Select(item => item.Title).Should().Equal("Exactly", "After");
    }

    [Fact]
    public void Apply_WithTo_KeepsItemsOnOrBeforeToAndDropsUndated()
    {
        // Arrange
        AggregatedItem[] items =
        [
            TestItems.Create("Before", date: TestItems.Day(1)),
            TestItems.Create("Exactly", date: TestItems.Day(2)),
            TestItems.Create("After", date: TestItems.Day(3)),
            TestItems.Create("Undated"),
        ];

        // Act
        var result = AggregatedItemFilter.Apply(items, new AggregationQuery { To = TestItems.Day(2) });

        // Assert
        result.Select(item => item.Title).Should().Equal("Before", "Exactly");
    }

    [Fact]
    public void Apply_WithToAtLastTickOfDay_IncludesWholeDayAndExcludesNextMidnight()
    {
        // Arrange
        var nextMidnight = new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);
        AggregatedItem[] items =
        [
            TestItems.Create("LateEvening", date: new DateTimeOffset(2026, 1, 31, 23, 59, 59, TimeSpan.Zero)),
            TestItems.Create("NextMidnight", date: nextMidnight),
        ];

        // Act
        var result = AggregatedItemFilter.Apply(items, new AggregationQuery { To = nextMidnight.AddTicks(-1) });

        // Assert
        result.Select(item => item.Title).Should().Equal("LateEvening");
    }

    [Fact]
    public void Apply_WithCategoryAndDateRange_AppliesAllFiltersTogether()
    {
        // Arrange
        AggregatedItem[] items =
        [
            TestItems.Create("Match", date: TestItems.Day(2), category: "news"),
            TestItems.Create("WrongCategory", date: TestItems.Day(2), category: "weather"),
            TestItems.Create("OutOfRange", date: TestItems.Day(5), category: "news"),
        ];
        var query = new AggregationQuery { Category = "news", From = TestItems.Day(1), To = TestItems.Day(3) };

        // Act
        var result = AggregatedItemFilter.Apply(items, query);

        // Assert
        result.Select(item => item.Title).Should().Equal("Match");
    }
}
