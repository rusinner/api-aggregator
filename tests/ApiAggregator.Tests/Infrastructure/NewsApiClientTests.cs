using System.Net;
using ApiAggregator.Core.Models;
using ApiAggregator.Infrastructure.Clients.NewsApi;
using ApiAggregator.Infrastructure.Options;

namespace ApiAggregator.Tests.Infrastructure;

public sealed class NewsApiClientTests
{
    private const string BaseUrl = "https://newsapi.example/";
    private const string ApiKey = "news-test-key-456";

    // Shape taken from the NewsAPI "everything" documentation, including a removed article.
    private const string ArticlesResponse = """
        {
          "status": "ok",
          "totalResults": 3,
          "articles": [
            {
              "source": { "id": "the-verge", "name": "The Verge" },
              "author": "Jane Doe",
              "title": ".NET 10 released",
              "description": "Microsoft ships .NET 10 LTS.",
              "url": "https://www.theverge.com/dotnet-10",
              "urlToImage": "https://www.theverge.com/image.jpg",
              "publishedAt": "2026-11-11T09:30:00Z",
              "content": "Long content..."
            },
            {
              "source": { "id": null, "name": "[Removed]" },
              "author": null,
              "title": "[Removed]",
              "description": "[Removed]",
              "url": "https://removed.com",
              "urlToImage": null,
              "publishedAt": "1970-01-01T00:00:00Z",
              "content": "[Removed]"
            },
            {
              "source": { "id": null, "name": "Dev Blog" },
              "author": null,
              "title": "Minimal article",
              "description": null,
              "url": "not a url",
              "urlToImage": null,
              "publishedAt": null,
              "content": null
            }
          ]
        }
        """;

    [Fact]
    public async Task FetchAsync_WithQuery_SendsKeyInHeaderNotInUrl()
    {
        // Arrange
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, ArticlesResponse);
        var client = CreateClient(handler, pageSize: 15);

        // Act
        await client.FetchAsync(new AggregationQuery { Query = "c# & .net" }, TestContext.Current.CancellationToken);

        // Assert
        var request = handler.LastRequest!;
        request.RequestUri!.AbsoluteUri.Should().Be(
            "https://newsapi.example/v2/everything?q=c%23%20%26%20.net&searchIn=title,description&pageSize=15&sortBy=publishedAt");
        request.Headers.GetValues("X-Api-Key").Should().Equal(ApiKey);
        request.RequestUri.AbsoluteUri.Should().NotContain(ApiKey);
    }

    [Theory]
    [InlineData("en", "https://newsapi.example/v2/everything?q=dotnet&searchIn=title,description&pageSize=20&sortBy=publishedAt&language=en")]
    [InlineData(null, "https://newsapi.example/v2/everything?q=dotnet&searchIn=title,description&pageSize=20&sortBy=publishedAt")]
    [InlineData("", "https://newsapi.example/v2/everything?q=dotnet&searchIn=title,description&pageSize=20&sortBy=publishedAt")]
    public async Task FetchAsync_WithLanguageSetting_AddsLanguageOnlyWhenConfigured(string? language, string expectedUri)
    {
        // Arrange
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, ArticlesResponse);
        var client = CreateClient(handler, language: language);

        // Act
        await client.FetchAsync(new AggregationQuery { Query = "dotnet" }, TestContext.Current.CancellationToken);

        // Assert
        handler.LastRequest!.RequestUri!.AbsoluteUri.Should().Be(expectedUri);
    }

    [Fact]
    public async Task FetchAsync_WithSuccessfulResponse_MapsArticlesAndDropsRemovedOnes()
    {
        // Arrange
        var client = CreateClient(StubHttpMessageHandler.Returning(HttpStatusCode.OK, ArticlesResponse));

        // Act
        var items = await client.FetchAsync(new AggregationQuery { Query = "dotnet" }, TestContext.Current.CancellationToken);

        // Assert
        items.Select(item => item.Title).Should().Equal(".NET 10 released", "Minimal article");

        var full = items[0];
        full.Source.Should().Be("NewsAPI");
        full.Description.Should().Be("Microsoft ships .NET 10 LTS.");
        full.Date.Should().Be(new DateTimeOffset(2026, 11, 11, 9, 30, 0, TimeSpan.Zero));
        full.Category.Should().Be("news");
        full.Url.Should().Be(new Uri("https://www.theverge.com/dotnet-10"));
        full.Extra.Should().Contain("sourceName", "The Verge").And.Contain("author", "Jane Doe");
    }

    [Fact]
    public async Task FetchAsync_WithMissingOptionalFields_MapsThemToNull()
    {
        // Arrange
        var client = CreateClient(StubHttpMessageHandler.Returning(HttpStatusCode.OK, ArticlesResponse));

        // Act
        var items = await client.FetchAsync(new AggregationQuery { Query = "dotnet" }, TestContext.Current.CancellationToken);

        // Assert
        var minimal = items.Single(item => item.Title == "Minimal article");
        minimal.Description.Should().BeNull();
        minimal.Date.Should().BeNull();
        minimal.Url.Should().BeNull();
        minimal.Extra.Should().ContainKey("sourceName").And.NotContainKey("author");
    }

    [Fact]
    public async Task FetchAsync_WithErrorStatusAndJsonBody_ThrowsWithStatusAndErrorCode()
    {
        // Arrange
        var client = CreateClient(StubHttpMessageHandler.Returning(
            HttpStatusCode.TooManyRequests,
            """{ "status": "error", "code": "rateLimited", "message": "You have made too many requests recently." }"""));

        // Act
        var act = () => client.FetchAsync(new AggregationQuery { Query = "dotnet" }, TestContext.Current.CancellationToken);

        // Assert
        var exception = await act.Should().ThrowAsync<HttpRequestException>();
        exception.Which.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        exception.Which.Message.Should().Be("NewsAPI returned 429 with error code 'rateLimited'.");
    }

    [Fact]
    public async Task FetchAsync_WithErrorStatusAndHtmlBody_ThrowsWithStatusOnly()
    {
        // Arrange
        var client = CreateClient(StubHttpMessageHandler.Returning(HttpStatusCode.BadGateway, "<html>Bad gateway</html>"));

        // Act
        var act = () => client.FetchAsync(new AggregationQuery { Query = "dotnet" }, TestContext.Current.CancellationToken);

        // Assert
        var exception = await act.Should().ThrowAsync<HttpRequestException>();
        exception.Which.StatusCode.Should().Be(HttpStatusCode.BadGateway);
        exception.Which.Message.Should().Be("NewsAPI returned 502 with error code 'none'.");
    }

    [Fact]
    public async Task FetchAsync_WithSuccessStatusButErrorBody_ThrowsInvalidData()
    {
        // Arrange
        var client = CreateClient(StubHttpMessageHandler.Returning(
            HttpStatusCode.OK,
            """{ "status": "error", "code": "unexpectedError", "message": "Something went wrong." }"""));

        // Act
        var act = () => client.FetchAsync(new AggregationQuery { Query = "dotnet" }, TestContext.Current.CancellationToken);

        // Assert
        (await act.Should().ThrowAsync<InvalidDataException>())
            .Which.Message.Should().Be("NewsAPI returned status 'error' with error code 'unexpectedError'.");
    }

    [Theory]
    [InlineData(null, "dotnet", "API key is not configured.")]
    [InlineData("", "dotnet", "API key is not configured.")]
    [InlineData(ApiKey, null, "Requires the 'query' parameter.")]
    [InlineData(ApiKey, " ", "Requires the 'query' parameter.")]
    [InlineData(ApiKey, "dotnet", null)]
    public void GetSkipReason_ForKeyAndQuery_ReturnsExpectedReason(string? apiKey, string? searchText, string? expectedReason)
    {
        // Arrange
        var client = CreateClient(StubHttpMessageHandler.Returning(HttpStatusCode.OK, ArticlesResponse), apiKey: apiKey);

        // Act
        var reason = client.GetSkipReason(new AggregationQuery { Query = searchText, City = "Athens" });

        // Assert
        reason.Should().Be(expectedReason);
    }

    private static NewsApiClient CreateClient(
        StubHttpMessageHandler handler,
        string? apiKey = ApiKey,
        int pageSize = 20,
        string? language = null) =>
        new(
            handler.CreateClient(BaseUrl),
            Microsoft.Extensions.Options.Options.Create(new NewsApiOptions
            {
                BaseUrl = new Uri(BaseUrl),
                ApiKey = apiKey,
                PageSize = pageSize,
                Language = language,
            }));
}
