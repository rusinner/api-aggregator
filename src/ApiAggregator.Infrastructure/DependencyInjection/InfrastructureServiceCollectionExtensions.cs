using ApiAggregator.Core.Interfaces;
using ApiAggregator.Infrastructure.Clients.GitHub;
using ApiAggregator.Infrastructure.Clients.NewsApi;
using ApiAggregator.Infrastructure.Clients.OpenWeatherMap;
using ApiAggregator.Infrastructure.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ApiAggregator.Infrastructure.DependencyInjection;

// Composition of the infrastructure layer. Adding a new source is one client class
// plus one AddExternalApiClient line below.
public static class InfrastructureServiceCollectionExtensions
{
    // Generic and free of personal data; GitHub and NewsAPI reject requests without a User-Agent.
    private const string UserAgent = "ApiAggregator/1.0";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddExternalApiClient<OpenWeatherMapClient, OpenWeatherMapOptions>(OpenWeatherMapOptions.SectionName);
        services.AddExternalApiClient<NewsApiClient, NewsApiOptions>(NewsApiOptions.SectionName);
        services.AddExternalApiClient<GitHubClient, GitHubOptions>(GitHubOptions.SectionName);

        return services;
    }

    private static void AddExternalApiClient<TClient, TOptions>(this IServiceCollection services, string sectionName)
        where TClient : class, IExternalApiClient
        where TOptions : ExternalApiOptions
    {
        services.AddOptions<TOptions>()
            .BindConfiguration(sectionName)
            .ValidateDataAnnotations()
            .Validate(options => options.BaseUrl is { IsAbsoluteUri: true }, $"{sectionName}:BaseUrl must be an absolute URL.")
            .ValidateOnStart();

        // Registered by concrete type, so each client gets its own named HttpClient configuration.
        // AddHttpClient<IExternalApiClient, TClient> would name all of them after the interface
        // and they would share (and overwrite) one BaseAddress.
        services.AddHttpClient<TClient>((serviceProvider, httpClient) =>
        {
            var options = serviceProvider.GetRequiredService<IOptions<TOptions>>().Value;
            httpClient.BaseAddress = WithTrailingSlash(options.BaseUrl!);
            httpClient.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
            httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        });

        // AggregationService receives every source through IEnumerable<IExternalApiClient>.
        services.AddTransient<IExternalApiClient>(serviceProvider => serviceProvider.GetRequiredService<TClient>());
    }

    // Without the trailing slash a relative path replaces the last segment of the base URL
    // instead of being appended to it.
    private static Uri WithTrailingSlash(Uri baseUrl) =>
        baseUrl.AbsoluteUri.EndsWith('/') ? baseUrl : new Uri(baseUrl.AbsoluteUri + "/");
}
