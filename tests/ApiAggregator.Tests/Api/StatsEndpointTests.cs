using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ApiAggregator.Infrastructure.Clients.GitHub;
using ApiAggregator.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ApiAggregator.Tests.Api;

// Runs the whole application (aggregation, cache, resilience, statistics) with only GitHub's
// network replaced, to check what /api/stats reports end to end.
public sealed class StatsEndpointTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private const string OneRepository =
        """{ "items": [ { "full_name": "dotnet/runtime", "html_url": "https://github.com/dotnet/runtime" } ] }""";

    [Fact]
    public async Task Get_BeforeAnyCall_ReturnsThresholdsAndNoApis()
    {
        // Arrange
        var client = CreateClient(new ScriptedHttpMessageHandler((_, _) => Task.FromResult(Respond(OneRepository))));

        // Act
        var stats = await client.GetFromJsonAsync<JsonElement>("/api/stats", TestContext.Current.CancellationToken);

        // Assert
        stats.GetProperty("fastThresholdMs").GetInt32().Should().Be(100);
        stats.GetProperty("slowThresholdMs").GetInt32().Should().Be(200);
        stats.GetProperty("apis").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Get_AfterRepeatedAggregation_CountsOnlyRealCallsNotCacheHits()
    {
        // Arrange
        var network = new ScriptedHttpMessageHandler((_, _) => Task.FromResult(Respond(OneRepository)));
        var client = CreateClient(network);

        // Act: the second aggregation is served from the cache.
        for (var call = 0; call < 2; call++)
        {
            var aggregate = await client.GetAsync("/api/aggregate?query=dotnet", TestContext.Current.CancellationToken);
            aggregate.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        var stats = await client.GetFromJsonAsync<JsonElement>("/api/stats", TestContext.Current.CancellationToken);

        // Assert
        network.CallCount.Should().Be(1);
        var github = stats.GetProperty("apis").EnumerateArray().Single();
        github.GetProperty("api").GetString().Should().Be("GitHub");
        github.GetProperty("totalRequests").GetInt64().Should().Be(1);
        github.GetProperty("failedRequests").GetInt64().Should().Be(0);
        var bucketTotal = github.GetProperty("fast").GetProperty("requests").GetInt64()
            + github.GetProperty("average").GetProperty("requests").GetInt64()
            + github.GetProperty("slow").GetProperty("requests").GetInt64();
        bucketTotal.Should().Be(1);
    }

    // A fresh host per test: statistics and cache are singletons and must not leak between tests.
    // The "Testing" environment skips user-secrets, and the keys are blanked explicitly, so no
    // test can ever call the real OpenWeatherMap or NewsAPI.
    private HttpClient CreateClient(HttpMessageHandler gitHubNetwork) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("OpenWeatherMap:ApiKey", string.Empty);
            builder.UseSetting("NewsApi:ApiKey", string.Empty);
            builder.ConfigureTestServices(services =>
                services.AddHttpClient<GitHubClient>().ConfigurePrimaryHttpMessageHandler(() => gitHubNetwork));
        }).CreateClient();

    private static HttpResponseMessage Respond(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}
