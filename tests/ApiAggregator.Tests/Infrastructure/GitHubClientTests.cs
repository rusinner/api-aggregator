using System.Net;
using ApiAggregator.Core.Models;
using ApiAggregator.Infrastructure.Clients.GitHub;
using ApiAggregator.Infrastructure.Options;

namespace ApiAggregator.Tests.Infrastructure;

public sealed class GitHubClientTests
{
    private const string BaseUrl = "https://api.github.example/";

    // Shape taken from the GitHub "search repositories" documentation.
    private const string SearchResponse = """
        {
          "total_count": 2,
          "incomplete_results": false,
          "items": [
            {
              "id": 210716005,
              "name": "runtime",
              "full_name": "dotnet/runtime",
              "html_url": "https://github.com/dotnet/runtime",
              "description": ".NET is a cross-platform runtime for cloud, mobile, desktop, and IoT apps.",
              "stargazers_count": 16500,
              "forks_count": 5100,
              "language": "C#",
              "updated_at": "2026-12-10T08:15:30Z",
              "pushed_at": "2026-12-10T08:10:00Z"
            },
            {
              "id": 42,
              "name": "notes",
              "full_name": "someone/notes",
              "html_url": "https://github.com/someone/notes",
              "description": null,
              "stargazers_count": 0,
              "forks_count": 0,
              "language": null,
              "updated_at": null
            }
          ]
        }
        """;

    [Fact]
    public async Task FetchAsync_WithoutToken_SendsAnonymousVersionedRequest()
    {
        // Arrange
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, SearchResponse);
        var client = CreateClient(handler, token: null, pageSize: 5);

        // Act
        await client.FetchAsync(new AggregationQuery { Query = "web api" }, TestContext.Current.CancellationToken);

        // Assert
        var request = handler.LastRequest!;
        request.RequestUri!.AbsoluteUri.Should().Be("https://api.github.example/search/repositories?q=web%20api&per_page=5");
        request.Headers.Accept.ToString().Should().Be("application/vnd.github+json");
        request.Headers.GetValues("X-GitHub-Api-Version").Should().Equal("2022-11-28");
        request.Headers.Authorization.Should().BeNull();
    }

    [Fact]
    public async Task FetchAsync_WithToken_SendsBearerAuthorization()
    {
        // Arrange
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, SearchResponse);
        var client = CreateClient(handler, token: "gh-test-token");

        // Act
        await client.FetchAsync(new AggregationQuery { Query = "dotnet" }, TestContext.Current.CancellationToken);

        // Assert
        handler.LastRequest!.Headers.Authorization!.Scheme.Should().Be("Bearer");
        handler.LastRequest.Headers.Authorization.Parameter.Should().Be("gh-test-token");
    }

    [Fact]
    public async Task FetchAsync_WithSuccessfulResponse_MapsRepositories()
    {
        // Arrange
        var client = CreateClient(StubHttpMessageHandler.Returning(HttpStatusCode.OK, SearchResponse));

        // Act
        var items = await client.FetchAsync(new AggregationQuery { Query = "dotnet" }, TestContext.Current.CancellationToken);

        // Assert
        items.Select(item => item.Title).Should().Equal("dotnet/runtime", "someone/notes");

        var runtime = items[0];
        runtime.Source.Should().Be("GitHub");
        runtime.Description.Should().Be(".NET is a cross-platform runtime for cloud, mobile, desktop, and IoT apps.");
        runtime.Date.Should().Be(new DateTimeOffset(2026, 12, 10, 8, 15, 30, TimeSpan.Zero));
        runtime.Category.Should().Be("repository");
        runtime.Url.Should().Be(new Uri("https://github.com/dotnet/runtime"));
        runtime.Extra.Should().Contain("stars", 16500).And.Contain("forks", 5100).And.Contain("language", "C#");
    }

    [Fact]
    public async Task FetchAsync_WithMissingOptionalFields_MapsThemToNullAndOmitsLanguage()
    {
        // Arrange
        var client = CreateClient(StubHttpMessageHandler.Returning(HttpStatusCode.OK, SearchResponse));

        // Act
        var items = await client.FetchAsync(new AggregationQuery { Query = "dotnet" }, TestContext.Current.CancellationToken);

        // Assert
        var notes = items.Single(item => item.Title == "someone/notes");
        notes.Description.Should().BeNull();
        notes.Date.Should().BeNull();
        notes.Extra.Should().NotContainKey("language");
    }

    [Fact]
    public async Task FetchAsync_WithRepositoryWithoutName_SkipsIt()
    {
        // Arrange
        var client = CreateClient(StubHttpMessageHandler.Returning(
            HttpStatusCode.OK,
            """{ "total_count": 2, "items": [ { "full_name": null }, { "full_name": "owner/repo" } ] }"""));

        // Act
        var items = await client.FetchAsync(new AggregationQuery { Query = "dotnet" }, TestContext.Current.CancellationToken);

        // Assert
        items.Select(item => item.Title).Should().Equal("owner/repo");
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.UnprocessableEntity)]
    public async Task FetchAsync_WithNonSuccessStatus_ThrowsWithStatusCode(HttpStatusCode statusCode)
    {
        // Arrange
        var client = CreateClient(StubHttpMessageHandler.Returning(statusCode, """{ "message": "API rate limit exceeded" }"""));

        // Act
        var act = () => client.FetchAsync(new AggregationQuery { Query = "dotnet" }, TestContext.Current.CancellationToken);

        // Assert
        (await act.Should().ThrowAsync<HttpRequestException>()).Which.StatusCode.Should().Be(statusCode);
    }

    [Theory]
    [InlineData(null, "Requires the 'query' parameter.")]
    [InlineData("  ", "Requires the 'query' parameter.")]
    [InlineData("dotnet", null)]
    public void GetSkipReason_WithoutToken_DependsOnlyOnQuery(string? searchText, string? expectedReason)
    {
        // Arrange
        var client = CreateClient(StubHttpMessageHandler.Returning(HttpStatusCode.OK, SearchResponse), token: null);

        // Act
        var reason = client.GetSkipReason(new AggregationQuery { Query = searchText, City = "Athens" });

        // Assert
        reason.Should().Be(expectedReason);
    }

    private static GitHubClient CreateClient(StubHttpMessageHandler handler, string? token = null, int pageSize = 20) =>
        new(
            handler.CreateClient(BaseUrl),
            Microsoft.Extensions.Options.Options.Create(new GitHubOptions
            {
                BaseUrl = new Uri(BaseUrl),
                Token = token,
                PageSize = pageSize,
            }));
}
