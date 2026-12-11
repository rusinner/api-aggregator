using ApiAggregator.Core.Interfaces;
using ApiAggregator.Infrastructure.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ApiAggregator.Tests.Infrastructure;

public sealed class InfrastructureRegistrationTests
{
    private static readonly Dictionary<string, string?> ValidSettings = new()
    {
        ["OpenWeatherMap:BaseUrl"] = "https://owm.example/base",
        ["OpenWeatherMap:TimeoutSeconds"] = "7",
        ["NewsApi:BaseUrl"] = "https://news.example/",
        ["NewsApi:TimeoutSeconds"] = "8",
        ["GitHub:BaseUrl"] = "https://github.example/api",
        ["GitHub:TimeoutSeconds"] = "9",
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

    [Theory]
    [InlineData("OpenWeatherMapClient", "https://owm.example/base/", 7)]
    [InlineData("NewsApiClient", "https://news.example/", 8)]
    [InlineData("GitHubClient", "https://github.example/api/", 9)]
    public void AddInfrastructure_WithValidConfiguration_ConfiguresEachNamedHttpClientFromItsSection(
        string httpClientName,
        string expectedBaseAddress,
        int expectedTimeoutSeconds)
    {
        // Arrange
        using var provider = BuildProvider(ValidSettings);
        var factory = provider.GetRequiredService<IHttpClientFactory>();

        // Act
        using var httpClient = factory.CreateClient(httpClientName);

        // Assert
        httpClient.BaseAddress.Should().Be(new Uri(expectedBaseAddress));
        httpClient.Timeout.Should().Be(TimeSpan.FromSeconds(expectedTimeoutSeconds));
        httpClient.DefaultRequestHeaders.UserAgent.ToString().Should().Be("ApiAggregator/1.0");
    }

    [Theory]
    [InlineData("OpenWeatherMap:BaseUrl", null)]
    [InlineData("OpenWeatherMap:BaseUrl", "relative/path")]
    [InlineData("OpenWeatherMap:TimeoutSeconds", "0")]
    [InlineData("OpenWeatherMap:TimeoutSeconds", "61")]
    [InlineData("NewsApi:BaseUrl", null)]
    [InlineData("NewsApi:PageSize", "0")]
    [InlineData("NewsApi:PageSize", "101")]
    [InlineData("NewsApi:Language", "english")]
    [InlineData("NewsApi:Language", "e&n")]
    [InlineData("GitHub:BaseUrl", "not/absolute")]
    [InlineData("GitHub:PageSize", "101")]
    public void AddInfrastructure_WithInvalidSetting_FailsStartupValidation(string key, string? value)
    {
        // Arrange
        var settings = new Dictionary<string, string?>(ValidSettings) { [key] = value };
        using var provider = BuildProvider(settings);

        // Act
        var act = () => provider.GetRequiredService<IStartupValidator>().Validate();

        // Assert
        var sectionName = key.Split(':')[0];
        act.Should().Throw<OptionsValidationException>()
            .Which.OptionsType.Name.Should().Be($"{sectionName}Options");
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
