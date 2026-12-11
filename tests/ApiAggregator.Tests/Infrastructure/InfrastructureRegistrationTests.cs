using ApiAggregator.Core.Interfaces;
using ApiAggregator.Infrastructure.Caching;
using ApiAggregator.Infrastructure.DependencyInjection;
using ApiAggregator.Infrastructure.Monitoring;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ApiAggregator.Tests.Infrastructure;

public sealed class InfrastructureRegistrationTests
{
    private static readonly Dictionary<string, string?> ValidSettings = new()
    {
        ["OpenWeatherMap:BaseUrl"] = "https://owm.example/base",
        ["OpenWeatherMap:TotalTimeout"] = "00:00:07",
        ["NewsApi:BaseUrl"] = "https://news.example/",
        ["NewsApi:TotalTimeout"] = "00:00:08",
        ["GitHub:BaseUrl"] = "https://github.example/api",
        ["GitHub:TotalTimeout"] = "00:00:09",
    };

    [Fact]
    public void AddInfrastructure_WithValidConfiguration_RegistersEverySourceAsExternalApiClient()
    {
        // Arrange
        using var provider = BuildProvider(ValidSettings);

        // Act
        var clients = provider.GetServices<IExternalApiClient>();

        // Assert
        clients.Select(client => client.Name).Should().BeEquivalentTo("OpenWeatherMap", "NewsAPI", "GitHub");
    }

    [Fact]
    public void AddInfrastructure_RegistersOneSharedResultCache()
    {
        // Arrange
        using var provider = BuildProvider(ValidSettings);

        // Act
        var first = provider.GetRequiredService<ISourceResultCache>();
        var second = provider.GetRequiredService<ISourceResultCache>();

        // Assert
        first.Should().BeOfType<MemorySourceResultCache>().And.BeSameAs(second);
    }

    [Fact]
    public void AddInfrastructure_RegistersAnomalyMonitorAsHostedService()
    {
        // Arrange
        using var provider = BuildProvider(ValidSettings);

        // Act
        var hostedServices = provider.GetServices<IHostedService>();

        // Assert
        hostedServices.Should().ContainSingle(service => service is PerformanceAnomalyMonitor);
    }

    [Theory]
    [InlineData("OpenWeatherMapClient", "https://owm.example/base/")]
    [InlineData("NewsApiClient", "https://news.example/")]
    [InlineData("GitHubClient", "https://github.example/api/")]
    public void AddInfrastructure_WithValidConfiguration_ConfiguresEachNamedHttpClientFromItsSection(
        string httpClientName,
        string expectedBaseAddress)
    {
        // Arrange
        using var provider = BuildProvider(ValidSettings);
        var factory = provider.GetRequiredService<IHttpClientFactory>();

        // Act
        using var httpClient = factory.CreateClient(httpClientName);

        // Assert
        httpClient.BaseAddress.Should().Be(new Uri(expectedBaseAddress));
        httpClient.Timeout.Should().Be(Timeout.InfiniteTimeSpan);
        httpClient.DefaultRequestHeaders.UserAgent.ToString().Should().Be("ApiAggregator/1.0");
    }

    [Theory]
    [InlineData("OpenWeatherMap:BaseUrl", null)]
    [InlineData("OpenWeatherMap:BaseUrl", "relative/path")]
    [InlineData("OpenWeatherMap:TotalTimeout", "00:00:00")]
    [InlineData("OpenWeatherMap:TotalTimeout", "00:01:01")]
    [InlineData("OpenWeatherMap:AttemptTimeout", "00:00:00.001")]
    [InlineData("OpenWeatherMap:AttemptTimeout", "00:00:16")]
    [InlineData("OpenWeatherMap:AttemptTimeout", "00:00:07")]
    [InlineData("OpenWeatherMap:MaxRetryAttempts", "0")]
    [InlineData("OpenWeatherMap:MaxRetryAttempts", "6")]
    [InlineData("OpenWeatherMap:RetryBaseDelay", "00:00:11")]
    [InlineData("NewsApi:BaseUrl", null)]
    [InlineData("NewsApi:PageSize", "0")]
    [InlineData("NewsApi:PageSize", "101")]
    [InlineData("NewsApi:Language", "english")]
    [InlineData("NewsApi:Language", "e&n")]
    [InlineData("GitHub:BaseUrl", "not/absolute")]
    [InlineData("GitHub:PageSize", "101")]
    [InlineData("Cache:FreshTtl", "00:00:00")]
    [InlineData("Cache:StaleTtl", "00:05:00")]
    [InlineData("Cache:MaxEntries", "0")]
    [InlineData("Statistics:FastThresholdMs", "200")]
    [InlineData("Statistics:MaxSamplesPerApi", "0")]
    [InlineData("AnomalyDetection:CheckInterval", "00:00:00")]
    [InlineData("AnomalyDetection:RecentWindow", "00:00:00")]
    [InlineData("AnomalyDetection:ThresholdPercent", "0")]
    public void AddInfrastructure_WithInvalidSetting_FailsStartupValidation(string key, string? value)
    {
        // Arrange
        var settings = new Dictionary<string, string?>(ValidSettings) { [key] = value };
        using var provider = BuildProvider(settings);

        // Act
        var thrown = Record.Exception(() => provider.GetRequiredService<IStartupValidator>().Validate());

        // Assert: the resilience package validates its own options from ours too, so several
        // failures can be reported together; ours must be among them.
        var sectionName = key.Split(':')[0];
        thrown.Should().NotBeNull();
        IEnumerable<Exception> failures = thrown is AggregateException aggregate ? aggregate.InnerExceptions : [thrown!];
        failures.OfType<OptionsValidationException>()
            .Should().Contain(failure => failure.OptionsType.Name == $"{sectionName}Options");
    }

    private static ServiceProvider BuildProvider(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddLogging();
        services.AddInfrastructure();

        return services.BuildServiceProvider();
    }
}
