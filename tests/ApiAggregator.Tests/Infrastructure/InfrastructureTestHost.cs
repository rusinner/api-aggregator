using System.Globalization;
using ApiAggregator.Infrastructure.Clients.GitHub;
using ApiAggregator.Infrastructure.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ApiAggregator.Tests.Infrastructure;

// Builds the real infrastructure registrations (resilience, statistics, cache) with only the
// GitHub client's network replaced, using tiny delays and timeouts so tests stay fast.
internal static class InfrastructureTestHost
{
    public static ServiceProvider ForGitHub(HttpMessageHandler primaryHandler, int maxRetryAttempts = 2)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["GitHub:BaseUrl"] = "https://api.github.example/",
                ["GitHub:TotalTimeout"] = "00:00:05",
                ["GitHub:AttemptTimeout"] = "00:00:00.100",
                ["GitHub:MaxRetryAttempts"] = maxRetryAttempts.ToString(CultureInfo.InvariantCulture),
                ["GitHub:RetryBaseDelay"] = "00:00:00.001",
                ["OpenWeatherMap:BaseUrl"] = "https://owm.example/",
                ["NewsApi:BaseUrl"] = "https://news.example/",
            })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddLogging();
        services.AddInfrastructure();
        services.AddHttpClient<GitHubClient>().ConfigurePrimaryHttpMessageHandler(() => primaryHandler);

        return services.BuildServiceProvider();
    }
}
