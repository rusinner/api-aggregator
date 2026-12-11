using System.Net;
using System.Net.Http.Json;
using ApiAggregator.Core.Interfaces;
using ApiAggregator.Core.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace ApiAggregator.Tests.Api;

// Runs the real HTTP pipeline (routing, binding, validation, error handling)
// with the aggregation service replaced by a substitute.
public sealed class AggregateEndpointTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly IAggregationService _service = CreateServiceReturningEmptyResponse();

    [Fact]
    public async Task Get_WithValidParameters_Returns200AndPassesParsedQueryToService()
    {
        // Arrange
        _service.AggregateAsync(Arg.Any<AggregationQuery>(), Arg.Any<CancellationToken>())
            .Returns(new AggregationResponse
            {
                Items = [new AggregatedItem { Source = "News", Title = "Hello" }],
                Sources = [new SourceStatus { Source = "News", Outcome = SourceOutcome.Success, ItemCount = 1 }],
            });
        var client = CreateClient();

        // Act
        var response = await client.GetAsync(
            "/api/aggregate?query=%20dotnet%20&city=Athens&category=tech&from=2026-01-01&to=2026-01-31&sortBy=title&order=asc",
            TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        await _service.Received(1).AggregateAsync(
            Arg.Is<AggregationQuery>(query =>
                query.Query == "dotnet" &&
                query.City == "Athens" &&
                query.Category == "tech" &&
                query.From == new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero) &&
                query.To == new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero).AddTicks(-1) &&
                query.SortBy == SortField.Title &&
                query.Order == SortOrder.Asc),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Get_WithDateThatHasExplicitOffset_KeepsTheGivenOffset()
    {
        // Arrange
        var client = CreateClient();

        // Act
        await client.GetAsync("/api/aggregate?query=x&from=2026-01-01T10:00:00%2B03:00", TestContext.Current.CancellationToken);

        // Assert
        await _service.Received(1).AggregateAsync(
            Arg.Is<AggregationQuery>(query => query.From == new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.FromHours(3))),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Get_WithDateOnlyTo_BindsToLastTickOfThatDay()
    {
        // Arrange
        var client = CreateClient();

        // Act
        await client.GetAsync("/api/aggregate?query=x&to=2026-01-31", TestContext.Current.CancellationToken);

        // Assert
        await _service.Received(1).AggregateAsync(
            Arg.Is<AggregationQuery>(query => query.To == new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero).AddTicks(-1)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Get_WithToIncludingTime_BindsToExactInstant()
    {
        // Arrange
        var client = CreateClient();

        // Act
        await client.GetAsync("/api/aggregate?query=x&to=2026-01-31T10:00:00Z", TestContext.Current.CancellationToken);

        // Assert
        await _service.Received(1).AggregateAsync(
            Arg.Is<AggregationQuery>(query => query.To == new DateTimeOffset(2026, 1, 31, 10, 0, 0, TimeSpan.Zero)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Get_WithSameDateOnlyFromAndTo_Returns200ForThatSingleDay()
    {
        // Arrange
        var client = CreateClient();

        // Act
        var response = await client.GetAsync("/api/aggregate?query=x&from=2026-01-31&to=2026-01-31", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Get_WithValidParameters_SerializesEnumsAsCamelCaseStrings()
    {
        // Arrange
        _service.AggregateAsync(Arg.Any<AggregationQuery>(), Arg.Any<CancellationToken>())
            .Returns(new AggregationResponse
            {
                Items = [],
                Sources = [new SourceStatus { Source = "News", Outcome = SourceOutcome.Failed, Message = "x" }],
            });
        var client = CreateClient();

        // Act
        var body = await client.GetStringAsync("/api/aggregate?query=dotnet", TestContext.Current.CancellationToken);

        // Assert
        body.Should().Contain("\"outcome\":\"failed\"");
    }

    [Fact]
    public async Task Get_WithoutSortParameters_UsesDateDescendingDefaults()
    {
        // Arrange
        var client = CreateClient();

        // Act
        await client.GetAsync("/api/aggregate?city=Athens", TestContext.Current.CancellationToken);

        // Assert
        await _service.Received(1).AggregateAsync(
            Arg.Is<AggregationQuery>(query => query.SortBy == SortField.Date && query.Order == SortOrder.Desc),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("/api/aggregate", "query")]
    [InlineData("/api/aggregate?query=%20%20", "query")]
    [InlineData("/api/aggregate?query=x&from=2026-02-01&to=2026-01-01", "from")]
    [InlineData("/api/aggregate?query=x&sortBy=popularity", "sortBy")]
    [InlineData("/api/aggregate?query=x&sortBy=7", "sortBy")]
    [InlineData("/api/aggregate?query=x&order=sideways", "order")]
    [InlineData("/api/aggregate?query=x&from=not-a-date", "from")]
    public async Task Get_WithInvalidParameters_Returns400WithErrorForTheParameter(string url, string expectedErrorKey)
    {
        // Arrange
        var client = CreateClient();

        // Act
        var response = await client.GetAsync(url, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(TestContext.Current.CancellationToken);
        problem!.Errors.Keys.Should().Contain(expectedErrorKey);
        await _service.DidNotReceive().AggregateAsync(Arg.Any<AggregationQuery>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Get_WithTooLongQuery_Returns400()
    {
        // Arrange
        var client = CreateClient();
        var tooLong = new string('a', 201);

        // Act
        var response = await client.GetAsync($"/api/aggregate?query={tooLong}", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Get_WhenServiceThrows_Returns500ProblemDetailsWithoutExceptionDetails()
    {
        // Arrange
        _service.AggregateAsync(Arg.Any<AggregationQuery>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("secret connection string"));
        var client = CreateClient();

        // Act
        var response = await client.GetAsync("/api/aggregate?query=dotnet", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        body.Should().NotContain("secret connection string");
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestContext.Current.CancellationToken);
        problem!.Title.Should().Be("An unexpected error occurred.");
        problem.Extensions.Should().ContainKey("traceId");
    }

    // An unconfigured substitute returns null, which MVC turns into 204; tests that care
    // about the payload override this default.
    private static IAggregationService CreateServiceReturningEmptyResponse()
    {
        var service = Substitute.For<IAggregationService>();
        service.AggregateAsync(Arg.Any<AggregationQuery>(), Arg.Any<CancellationToken>())
            .Returns(new AggregationResponse { Items = [], Sources = [] });
        return service;
    }

    private HttpClient CreateClient() =>
        factory
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                services.AddSingleton(_service)))
            .CreateClient();
}
