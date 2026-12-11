using System.Net;
using System.Text;
using ApiAggregator.Core.Models;
using ApiAggregator.Infrastructure.Clients.GitHub;
using ApiAggregator.Infrastructure.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Polly.CircuitBreaker;

namespace ApiAggregator.Tests.Infrastructure;

// Exercises the real resilience pipeline registered by AddInfrastructure; only the network
// (primary handler) is replaced. Tiny delays and timeouts keep the tests fast.
public sealed class ResiliencePipelineTests
{
    private const string EmptySearchResult = """{ "total_count": 1, "items": [ { "full_name": "owner/repo" } ] }""";
    private static readonly AggregationQuery Query = new() { Query = "dotnet" };

    [Fact]
    public async Task FetchAsync_WhenFirstAttemptReturns503_RetriesAndSucceeds()
    {
        // Arrange
        var handler = new ScriptedHttpMessageHandler((attempt, _) =>
            Task.FromResult(attempt == 1 ? Respond(HttpStatusCode.ServiceUnavailable) : Respond(HttpStatusCode.OK, EmptySearchResult)));
        using var provider = BuildProvider(handler, maxRetryAttempts: 2);
        var client = provider.GetRequiredService<GitHubClient>();

        // Act
        var items = await client.FetchAsync(Query, TestContext.Current.CancellationToken);

        // Assert
        items.Should().ContainSingle().Which.Title.Should().Be("owner/repo");
        handler.CallCount.Should().Be(2);
    }

    [Fact]
    public async Task FetchAsync_WhenResponseIs400_DoesNotRetry()
    {
        // Arrange
        var handler = new ScriptedHttpMessageHandler((_, _) => Task.FromResult(Respond(HttpStatusCode.BadRequest)));
        using var provider = BuildProvider(handler, maxRetryAttempts: 2);
        var client = provider.GetRequiredService<GitHubClient>();

        // Act
        var act = () => client.FetchAsync(Query, TestContext.Current.CancellationToken);

        // Assert
        (await act.Should().ThrowAsync<HttpRequestException>()).Which.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        handler.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task FetchAsync_WhenEveryAttemptHangs_ThrowsTimeoutExceptionAfterAllRetries()
    {
        // Arrange
        var handler = new ScriptedHttpMessageHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return Respond(HttpStatusCode.OK, EmptySearchResult);
        });
        using var provider = BuildProvider(handler, maxRetryAttempts: 2);
        var client = provider.GetRequiredService<GitHubClient>();

        // Act
        var act = () => client.FetchAsync(Query, TestContext.Current.CancellationToken);

        // Assert
        await act.Should().ThrowAsync<TimeoutException>();
        handler.CallCount.Should().Be(3);
    }

    [Fact]
    public async Task FetchAsync_WhenFailuresReachThreshold_OpensCircuitAndStopsCallingTheApi()
    {
        // Arrange
        var handler = new ScriptedHttpMessageHandler((_, _) => Task.FromResult(Respond(HttpStatusCode.InternalServerError)));
        using var provider = BuildProvider(handler, maxRetryAttempts: 1);
        var client = provider.GetRequiredService<GitHubClient>();
        Exception? lastException = null;

        // Act
        for (var call = 0; call < 6; call++)
        {
            try
            {
                await client.FetchAsync(Query, TestContext.Current.CancellationToken);
            }
            catch (Exception exception) when (exception is HttpRequestException or BrokenCircuitException)
            {
                lastException = exception;
            }
        }

        // Assert: the breaker opens on the 5th failed attempt; every later call fails fast.
        handler.CallCount.Should().Be(5);
        lastException.Should().BeOfType<BrokenCircuitException>();
    }

    private static HttpResponseMessage Respond(HttpStatusCode statusCode, string body = "{}") =>
        new(statusCode) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static ServiceProvider BuildProvider(ScriptedHttpMessageHandler handler, int maxRetryAttempts)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["GitHub:BaseUrl"] = "https://api.github.example/",
                ["GitHub:TotalTimeout"] = "00:00:05",
                ["GitHub:AttemptTimeout"] = "00:00:00.100",
                ["GitHub:MaxRetryAttempts"] = maxRetryAttempts.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["GitHub:RetryBaseDelay"] = "00:00:00.001",
            })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddLogging();
        services.AddInfrastructure();
        services.AddHttpClient<GitHubClient>().ConfigurePrimaryHttpMessageHandler(() => handler);

        return services.BuildServiceProvider();
    }
}
