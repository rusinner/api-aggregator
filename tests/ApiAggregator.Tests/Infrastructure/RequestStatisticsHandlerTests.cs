using System.Net;
using System.Text;
using ApiAggregator.Core.Interfaces;
using ApiAggregator.Core.Models;
using ApiAggregator.Infrastructure.Clients.GitHub;
using Microsoft.Extensions.DependencyInjection;
using Polly.CircuitBreaker;

namespace ApiAggregator.Tests.Infrastructure;

// Verifies what counts as a call to an external API, using the real handler chain
// (resilience + statistics) with only the network replaced.
public sealed class RequestStatisticsHandlerTests
{
    private const string EmptySearch = """{ "items": [] }""";
    private static readonly AggregationQuery Query = new() { Query = "dotnet" };

    [Fact]
    public async Task FetchAsync_WhenFirstAttemptFailsAndRetrySucceeds_RecordsEachAttempt()
    {
        // Arrange
        var handler = new ScriptedHttpMessageHandler((attempt, _) => Task.FromResult(attempt == 1
            ? Respond(HttpStatusCode.ServiceUnavailable)
            : Respond(HttpStatusCode.OK, EmptySearch)));
        using var provider = InfrastructureTestHost.ForGitHub(handler);

        // Act
        await provider.GetRequiredService<GitHubClient>().FetchAsync(Query, TestContext.Current.CancellationToken);

        // Assert
        var github = provider.GetRequiredService<IRequestStatisticsStore>().GetSnapshot().Apis.Single();
        github.Api.Should().Be("GitHub");
        github.TotalRequests.Should().Be(2);
        github.FailedRequests.Should().Be(1);
    }

    [Fact]
    public async Task FetchAsync_WhenEveryAttemptTimesOut_RecordsEachAttemptAsFailed()
    {
        // Arrange
        var handler = new ScriptedHttpMessageHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return Respond(HttpStatusCode.OK);
        });
        using var provider = InfrastructureTestHost.ForGitHub(handler, maxRetryAttempts: 2);

        // Act
        var fetch = () => provider.GetRequiredService<GitHubClient>().FetchAsync(Query, TestContext.Current.CancellationToken);

        // Assert
        await fetch.Should().ThrowAsync<TimeoutException>();
        var github = provider.GetRequiredService<IRequestStatisticsStore>().GetSnapshot().Apis.Single();
        github.TotalRequests.Should().Be(3);
        github.FailedRequests.Should().Be(3);
        provider.GetRequiredService<IRequestStatisticsStore>().GetRecentSamples("GitHub")
            .Should().HaveCount(3).And.OnlyContain(sample => sample.Duration > TimeSpan.Zero);
    }

    [Fact]
    public async Task FetchAsync_WhenCircuitIsOpen_DoesNotRecordRejectedCalls()
    {
        // Arrange
        var handler = new ScriptedHttpMessageHandler((_, _) => Task.FromResult(Respond(HttpStatusCode.InternalServerError)));
        using var provider = InfrastructureTestHost.ForGitHub(handler, maxRetryAttempts: 1);
        var client = provider.GetRequiredService<GitHubClient>();

        // Act: the 5th failed attempt opens the circuit; later calls never reach the network.
        for (var call = 0; call < 6; call++)
        {
            try
            {
                await client.FetchAsync(Query, TestContext.Current.CancellationToken);
            }
            catch (Exception exception) when (exception is HttpRequestException or BrokenCircuitException)
            {
            }
        }

        // Assert
        var github = provider.GetRequiredService<IRequestStatisticsStore>().GetSnapshot().Apis.Single();
        github.TotalRequests.Should().Be(handler.CallCount).And.Be(5);
    }

    private static HttpResponseMessage Respond(HttpStatusCode statusCode, string body = "{}") =>
        new(statusCode) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}
