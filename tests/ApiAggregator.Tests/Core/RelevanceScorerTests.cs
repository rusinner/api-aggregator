using ApiAggregator.Core.Services;

namespace ApiAggregator.Tests.Core;

public sealed class RelevanceScorerTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Score_WithoutSearchText_ReturnsZero(string? searchText)
    {
        // Arrange
        var item = TestItems.Create("dotnet", description: "dotnet");

        // Act
        var score = RelevanceScorer.Score(item, searchText);

        // Assert
        score.Should().Be(0);
    }

    [Fact]
    public void Score_TermInTitleAndDescription_AddsBothWeights()
    {
        // Arrange
        var item = TestItems.Create("Dotnet 10 released", description: "What is new in DOTNET");

        // Act
        var score = RelevanceScorer.Score(item, "dotnet");

        // Assert
        score.Should().Be(3);
    }

    [Fact]
    public void Score_MultipleTerms_SumsEachMatchingTerm()
    {
        // Arrange
        var item = TestItems.Create("Azure functions", description: "Serverless on Azure with dotnet");

        // Act
        var score = RelevanceScorer.Score(item, "azure, dotnet missing");

        // Assert
        score.Should().Be(4);
    }

    [Fact]
    public void Score_RepeatedTerm_CountsOnce()
    {
        // Arrange
        var item = TestItems.Create("dotnet");

        // Act
        var score = RelevanceScorer.Score(item, "dotnet DOTNET dotnet");

        // Assert
        score.Should().Be(2);
    }
}
