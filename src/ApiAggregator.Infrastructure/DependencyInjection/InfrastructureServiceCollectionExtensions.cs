using ApiAggregator.Core.Interfaces;
using ApiAggregator.Core.Statistics;
using ApiAggregator.Infrastructure.Caching;
using ApiAggregator.Infrastructure.Clients.GitHub;
using ApiAggregator.Infrastructure.Clients.NewsApi;
using ApiAggregator.Infrastructure.Clients.OpenWeatherMap;
using ApiAggregator.Infrastructure.Http;
using ApiAggregator.Infrastructure.Monitoring;
using ApiAggregator.Infrastructure.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Polly;

namespace ApiAggregator.Infrastructure.DependencyInjection;

// Composition of the infrastructure layer. Adding a new source is one client class
// plus one AddExternalApiClient line below.
public static class InfrastructureServiceCollectionExtensions
{
    // Generic and free of personal data; GitHub and NewsAPI reject requests without a User-Agent.
    private const string UserAgent = "ApiAggregator/1.0";

    internal const int CircuitBreakerMinimumThroughput = 5;
    private const double CircuitBreakerFailureRatio = 0.5;
    private static readonly TimeSpan CircuitBreakerBreakDuration = TimeSpan.FromSeconds(30);

    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddOptions<CacheOptions>()
            .BindConfiguration(CacheOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // Singleton: the cache must outlive individual requests to be useful.
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ISourceResultCache, MemorySourceResultCache>();

        services.AddOptions<StatisticsOptions>()
            .BindConfiguration(StatisticsOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // Singleton: statistics accumulate across all requests and are shared by every client.
        services.AddSingleton<IRequestStatisticsStore, RequestStatisticsStore>();

        services.AddOptions<AnomalyDetectionOptions>()
            .BindConfiguration(AnomalyDetectionOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<PerformanceAnomalyDetector>();
        services.AddHostedService<PerformanceAnomalyMonitor>();

        services.AddExternalApiClient<OpenWeatherMapClient, OpenWeatherMapOptions>(OpenWeatherMapOptions.SectionName, OpenWeatherMapClient.SourceName);
        services.AddExternalApiClient<NewsApiClient, NewsApiOptions>(NewsApiOptions.SectionName, NewsApiClient.SourceName);
        services.AddExternalApiClient<GitHubClient, GitHubOptions>(GitHubOptions.SectionName, GitHubClient.SourceName);

        return services;
    }

    private static void AddExternalApiClient<TClient, TOptions>(
        this IServiceCollection services,
        string sectionName,
        string sourceName)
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
        var httpClientBuilder = services.AddHttpClient<TClient>((serviceProvider, httpClient) =>
            {
                var options = serviceProvider.GetRequiredService<IOptions<TOptions>>().Value;
                httpClient.BaseAddress = WithTrailingSlash(options.BaseUrl!);
                httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);

                // The resilience pipeline's total timeout governs; a second, independent
                // HttpClient timeout would only make the effective limit harder to reason about.
                httpClient.Timeout = Timeout.InfiniteTimeSpan;
            })
            // Added first, so it is the outermost handler and sees the pipeline's final exception.
            .AddHttpMessageHandler(() => new ResilienceExceptionTranslationHandler());

        httpClientBuilder
            .AddStandardResilienceHandler()
            .Configure((resilience, serviceProvider) =>
                ConfigureResilience(resilience, serviceProvider.GetRequiredService<IOptions<TOptions>>().Value));

        // Added after the resilience handler, so it runs inside it: every attempt, retries
        // included, is measured as a separate call to the external API.
        httpClientBuilder.AddHttpMessageHandler(serviceProvider =>
            new RequestStatisticsHandler(serviceProvider.GetRequiredService<IRequestStatisticsStore>(), sourceName));

        // AggregationService receives every source through IEnumerable<IExternalApiClient>.
        services.AddTransient<IExternalApiClient>(serviceProvider => serviceProvider.GetRequiredService<TClient>());
    }

    // Standard pipeline, outermost first: total timeout -> retry -> circuit breaker -> attempt timeout.
    // Retries cover transient failures only (HttpRequestException, 408, 429, 5xx, attempt timeouts).
    private static void ConfigureResilience(HttpStandardResilienceOptions resilience, ExternalApiOptions options)
    {
        resilience.TotalRequestTimeout.Timeout = options.TotalTimeout;
        resilience.AttemptTimeout.Timeout = options.AttemptTimeout;

        resilience.Retry.MaxRetryAttempts = options.MaxRetryAttempts;
        resilience.Retry.Delay = options.RetryBaseDelay;
        resilience.Retry.BackoffType = DelayBackoffType.Exponential;

        // Jitter spreads retries from many requests so they do not hit a recovering API in lockstep.
        resilience.Retry.UseJitter = true;

        // Open after at least 5 calls in 30 s with half of them failing, then fail fast for 30 s
        // instead of piling more load (and latency) onto an API that is already down.
        resilience.CircuitBreaker.SamplingDuration = ExternalApiOptions.CircuitBreakerSamplingDuration;
        resilience.CircuitBreaker.MinimumThroughput = CircuitBreakerMinimumThroughput;
        resilience.CircuitBreaker.FailureRatio = CircuitBreakerFailureRatio;
        resilience.CircuitBreaker.BreakDuration = CircuitBreakerBreakDuration;
    }

    // Without the trailing slash a relative path replaces the last segment of the base URL
    // instead of being appended to it.
    private static Uri WithTrailingSlash(Uri baseUrl) =>
        baseUrl.AbsoluteUri.EndsWith('/') ? baseUrl : new Uri(baseUrl.AbsoluteUri + "/");
}
