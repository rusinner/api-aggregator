using System.Net;
using ApiAggregator.Core.Interfaces;
using ApiAggregator.Core.Models;
using ApiAggregator.Core.Services;
using ApiAggregator.Infrastructure.Clients.OpenWeatherMap;
using ApiAggregator.Infrastructure.Options;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace ApiAggregator.Tests.Infrastructure;

public sealed class OpenWeatherMapClientTests
{
    private const string BaseUrl = "https://api.openweathermap.example/";
    private const string ApiKey = "owm-test-key-123";

    // Shape taken from the OpenWeatherMap "current weather data" documentation.
    private const string AthensResponse = """
        {
          "coord": { "lon": 23.7162, "lat": 37.9795 },
          "weather": [ { "id": 800, "main": "Clear", "description": "clear sky", "icon": "01d" } ],
          "main": { "temp": 18.46, "feels_like": 17.92, "temp_min": 17.1, "temp_max": 19.8, "pressure": 1015, "humidity": 55 },
          "wind": { "speed": 3.6, "deg": 200 },
          "dt": 1765450800,
          "sys": { "country": "GR", "sunrise": 1765431000, "sunset": 1765466000 },
          "timezone": 7200,
          "id": 264371,
          "name": "Athens",
          "cod": 200
        }
        """;

    [Fact]
    public async Task FetchAsync_WithCity_SendsEscapedCityMetricUnitsAndKey()
    {
        // Arrange
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, AthensResponse);
        var client = CreateClient(handler);

        // Act
        await client.FetchAsync(new AggregationQuery { City = "New York" }, TestContext.Current.CancellationToken);

        // Assert
        handler.LastRequest!.Method.Should().Be(HttpMethod.Get);
        handler.LastRequest.RequestUri!.AbsoluteUri.Should().Be(
            "https://api.openweathermap.example/data/2.5/weather?q=New%20York&units=metric&appid=owm-test-key-123");
    }

    [Fact]
    public async Task FetchAsync_WithSuccessfulResponse_MapsToSingleWeatherItem()
    {
        // Arrange
        var client = CreateClient(StubHttpMessageHandler.Returning(HttpStatusCode.OK, AthensResponse));

        // Act
        var items = await client.FetchAsync(new AggregationQuery { City = "Athens" }, TestContext.Current.CancellationToken);

        // Assert
        var item = items.Should().ContainSingle().Subject;
        item.Source.Should().Be("OpenWeatherMap");
        item.Title.Should().Be("Athens, GR: 18.5°C, clear sky");
        item.Description.Should().Be("Feels like 17.9°C, humidity 55%, wind 3.6 m/s.");
        item.Date.Should().Be(new DateTimeOffset(2025, 12, 11, 11, 0, 0, TimeSpan.Zero));
        item.Category.Should().Be("weather");
        item.Url.Should().Be(new Uri("https://openweathermap.org/city/264371"));
        item.Extra.Should().Contain("temperatureC", 18.46).And.Contain("humidityPercent", 55);
    }

    [Fact]
    public async Task FetchAsync_WhenCityIsUnknown_ReturnsEmptyList()
    {
        // Arrange
        var client = CreateClient(StubHttpMessageHandler.Returning(
            HttpStatusCode.NotFound,
            """{ "cod": "404", "message": "city not found" }"""));

        // Act
        var items = await client.FetchAsync(new AggregationQuery { City = "Atlantis" }, TestContext.Current.CancellationToken);

        // Assert
        items.Should().BeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task FetchAsync_WithNonSuccessStatus_ThrowsWithoutApiKeyInMessage(HttpStatusCode statusCode)
    {
        // Arrange
        var client = CreateClient(StubHttpMessageHandler.Returning(statusCode, """{ "cod": 401, "message": "error" }"""));

        // Act
        var act = () => client.FetchAsync(new AggregationQuery { City = "Athens" }, TestContext.Current.CancellationToken);

        // Assert
        var exception = await act.Should().ThrowAsync<HttpRequestException>();
        exception.Which.StatusCode.Should().Be(statusCode);
        exception.Which.ToString().Should().NotContain(ApiKey);
    }

    [Theory]
    [InlineData(null, "Athens", "API key is not configured.")]
    [InlineData("  ", "Athens", "API key is not configured.")]
    [InlineData(ApiKey, null, "Requires the 'city' parameter.")]
    [InlineData(ApiKey, " ", "Requires the 'city' parameter.")]
    [InlineData(ApiKey, "Athens", null)]
    public void GetSkipReason_ForKeyAndCity_ReturnsExpectedReason(string? apiKey, string? city, string? expectedReason)
    {
        // Arrange
        var client = CreateClient(StubHttpMessageHandler.Returning(HttpStatusCode.OK, AthensResponse), apiKey);

        // Act
        var reason = client.GetSkipReason(new AggregationQuery { Query = "anything", City = city });

        // Assert
        reason.Should().Be(expectedReason);
    }

    [Fact]
    public async Task AggregateAsync_WhenWeatherCallFails_KeepsApiKeyOutOfLogsAndResponse()
    {
        // Arrange
        var logger = new CapturingLogger<AggregationService>();
        var failingClients = new[]
        {
            CreateClient(StubHttpMessageHandler.Returning(HttpStatusCode.Unauthorized, """{ "cod": 401, "message": "Invalid API key" }""")),
            CreateClient(StubHttpMessageHandler.Throwing(new HttpRequestException("No such host is known. (api.openweathermap.example:443)"))),
            CreateClient(StubHttpMessageHandler.Throwing(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout of 10 seconds elapsing."))),
        };

        foreach (var client in failingClients)
        {
            var service = new AggregationService([client], Substitute.For<ISourceResultCache>(), logger);

            // Act
            var response = await service.AggregateAsync(new AggregationQuery { City = "Athens" }, TestContext.Current.CancellationToken);

            // Assert
            response.Sources.Should().ContainSingle().Which.Outcome.Should().Be(SourceOutcome.Failed);
            response.Sources[0].Message.Should().NotContain(ApiKey);
        }

        logger.Entries.Should().HaveCount(failingClients.Length).And.NotContain(entry => entry.Contains(ApiKey, StringComparison.Ordinal));
    }

    private static OpenWeatherMapClient CreateClient(StubHttpMessageHandler handler, string? apiKey = ApiKey) =>
        new(
            handler.CreateClient(BaseUrl),
            Microsoft.Extensions.Options.Options.Create(new OpenWeatherMapOptions { BaseUrl = new Uri(BaseUrl), ApiKey = apiKey }));
}
