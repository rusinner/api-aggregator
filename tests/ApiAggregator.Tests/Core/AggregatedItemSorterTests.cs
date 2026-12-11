using ApiAggregator.Core.Models;
using ApiAggregator.Core.Services;

namespace ApiAggregator.Tests.Core;

public sealed class AggregatedItemSorterTests
{
    private static readonly AggregatedItem[] DatedItems =
    [
        TestItems.Create("Middle", date: TestItems.Day(2)),
        TestItems.Create("Undated"),
        TestItems.Create("Oldest", date: TestItems.Day(1)),
        TestItems.Create("Newest", date: TestItems.Day(3)),
    ];

    [Fact]
    public void Sort_ByDateAscending_PutsOldestFirstAndUndatedLast()
    {
        // Arrange
        var query = new AggregationQuery { SortBy = SortField.Date, Order = SortOrder.Asc };

        // Act
        var result = AggregatedItemSorter.Sort(DatedItems, query);

        // Assert
        result.Select(item => item.Title).Should().Equal("Oldest", "Middle", "Newest", "Undated");
    }

    [Fact]
    public void Sort_ByDateDescending_PutsNewestFirstAndUndatedLast()
    {
        // Arrange
        var query = new AggregationQuery { SortBy = SortField.Date, Order = SortOrder.Desc };

        // Act
        var result = AggregatedItemSorter.Sort(DatedItems, query);

        // Assert
        result.Select(item => item.Title).Should().Equal("Newest", "Middle", "Oldest", "Undated");
    }

    [Theory]
    [InlineData(SortOrder.Asc, new[] { "apple", "Banana", "cherry" })]
    [InlineData(SortOrder.Desc, new[] { "cherry", "Banana", "apple" })]
    public void Sort_ByTitle_IgnoresCase(SortOrder order, string[] expected)
    {
        // Arrange
        AggregatedItem[] items = [TestItems.Create("Banana"), TestItems.Create("cherry"), TestItems.Create("apple")];

        // Act
        var result = AggregatedItemSorter.Sort(items, new AggregationQuery { SortBy = SortField.Title, Order = order });

        // Assert
        result.Select(item => item.Title).Should().Equal(expected);
    }

    [Theory]
    [InlineData(SortOrder.Asc, new[] { "GitHub", "News", "Weather" })]
    [InlineData(SortOrder.Desc, new[] { "Weather", "News", "GitHub" })]
    public void Sort_BySource_OrdersBySourceName(SortOrder order, string[] expected)
    {
        // Arrange
        AggregatedItem[] items =
        [
            TestItems.Create("x", source: "News"),
            TestItems.Create("y", source: "Weather"),
            TestItems.Create("z", source: "GitHub"),
        ];

        // Act
        var result = AggregatedItemSorter.Sort(items, new AggregationQuery { SortBy = SortField.Source, Order = order });

        // Assert
        result.Select(item => item.Source).Should().Equal(expected);
    }

    [Fact]
    public void Sort_ByRelevanceDescending_PutsBestMatchFirst()
    {
        // Arrange
        AggregatedItem[] items =
        [
            TestItems.Create("Unrelated"),
            TestItems.Create("Other", description: "mentions dotnet"),
            TestItems.Create("dotnet release", description: "dotnet news"),
        ];
        var query = new AggregationQuery { Query = "dotnet", SortBy = SortField.Relevance, Order = SortOrder.Desc };

        // Act
        var result = AggregatedItemSorter.Sort(items, query);

        // Assert
        result.Select(item => item.Title).Should().Equal("dotnet release", "Other", "Unrelated");
    }

    [Fact]
    public void Sort_WithEqualKeys_BreaksTiesByTitle()
    {
        // Arrange
        AggregatedItem[] items =
        [
            TestItems.Create("Zeta", source: "News"),
            TestItems.Create("Alpha", source: "News"),
            TestItems.Create("Mid", source: "News"),
        ];

        // Act
        var result = AggregatedItemSorter.Sort(items, new AggregationQuery { SortBy = SortField.Source, Order = SortOrder.Desc });

        // Assert
        result.Select(item => item.Title).Should().Equal("Alpha", "Mid", "Zeta");
    }
}
