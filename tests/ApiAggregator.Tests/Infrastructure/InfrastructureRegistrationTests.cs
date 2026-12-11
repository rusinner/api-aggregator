using ApiAggregator.Core.Interfaces;
using ApiAggregator.Infrastructure.Clients.OpenWeatherMap;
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
    };

    [Fact]
    public void AddInfrastructure_WithValidConfiguration_RegistersEverySourceAsExternalApiClient()
    {
        // Arrange
        using var provider = BuildProvider(ValidSettings);

        // Act
        var clients = provider.GetServices<IExternalApiClient>();

        // Assert
        clients.Select(client => client.Name).Should().BeEquivalentTo("OpenWeatherMap");
    }

    [Fact]
    public void AddInfrastructure_WithValidConfiguration_ConfiguresEachNamedHttpClientFromItsSection()
    {
        // Arrange
        using var provider = BuildProvider(ValidSettings);
        var factory = provider.GetRequiredService<IHttpClientFactory>();

        // Act
        using var httpClient = factory.CreateClient(nameof(OpenWeatherMapClient));

        // Assert
        httpClient.BaseAddress.Should().Be(new Uri("https://owm.example/base/"));
        httpClient.Timeout.Should().Be(TimeSpan.FromSeconds(7));
        httpClient.DefaultRequestHeaders.UserAgent.ToString().Should().Be("ApiAggregator/1.0");
    }

    [Theory]
    [InlineData("OpenWeatherMap:BaseUrl", null)]
    [InlineData("OpenWeatherMap:BaseUrl", "relative/path")]
    [InlineData("OpenWeatherMap:TimeoutSeconds", "0")]
    [InlineData("OpenWeatherMap:TimeoutSeconds", "61")]
    public void AddInfrastructure_WithInvalidSetting_FailsStartupValidation(string key, string? value)
    {
        // Arrange
        var settings = new Dictionary<string, string?>(ValidSettings) { [key] = value };
        using var provider = BuildProvider(settings);

        // Act
        var act = () => provider.GetRequiredService<IStartupValidator>().Validate();

        // Assert
        act.Should().Throw<OptionsValidationException>()
            .Which.OptionsName.Should().Be(Microsoft.Extensions.Options.Options.DefaultName);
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
