using ApiAggregator.Core.Models;
using ApiAggregator.Infrastructure.Caching;

namespace ApiAggregator.Tests.Infrastructure;

public sealed class SourceCacheKeyTests
{
    [Fact]
    public void For_WithQueryAndCity_NormalizesCaseAndWhitespace()
    {
        // Arrange
        var query = new AggregationQuery { Query = "  machine \t learning ", City = "new  york" };

        // Act
        var key = SourceCacheKey.For("News", query);

        // Assert
        key.Should().Be("News|query=MACHINE LEARNING|city=NEW YORK");
    }

    [Fact]
    public void For_WithoutQueryOrCity_UsesEmptyValues()
    {
        // Arrange
        var query = new AggregationQuery { City = "Athens" };

        // Act
        var key = SourceCacheKey.For("OpenWeatherMap", query);

        // Assert
        key.Should().Be("OpenWeatherMap|query=|city=ATHENS");
    }

    [Fact]
    public void For_IgnoresParametersAppliedAfterFetching()
    {
        // Arrange
        var plain = new AggregationQuery { Query = "dotnet" };
        var withFiltersAndSort = new AggregationQuery
        {
            Query = "dotnet",
            Category = "news",
            From = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
            To = new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero),
            SortBy = SortField.Relevance,
            Order = SortOrder.Asc,
        };

        // Act
        var plainKey = SourceCacheKey.For("GitHub", plain);
        var filteredKey = SourceCacheKey.For("GitHub", withFiltersAndSort);

        // Assert
        filteredKey.Should().Be(plainKey);
    }

    [Fact]
    public void For_WithDifferentSearchText_ProducesDifferentKeys()
    {
        // Arrange
        var dotnet = new AggregationQuery { Query = "dotnet" };
        var java = new AggregationQuery { Query = "java" };

        // Act
        var dotnetKey = SourceCacheKey.For("GitHub", dotnet);
        var javaKey = SourceCacheKey.For("GitHub", java);

        // Assert
        dotnetKey.Should().NotBe(javaKey);
    }
}
