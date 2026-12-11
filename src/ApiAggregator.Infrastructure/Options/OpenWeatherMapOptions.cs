namespace ApiAggregator.Infrastructure.Options;

// OpenWeatherMap settings. ApiKey comes from user-secrets or environment variables, never appsettings.
public sealed class OpenWeatherMapOptions : ExternalApiOptions
{
    public const string SectionName = "OpenWeatherMap";

    // Optional on purpose: without it the source is reported as skipped and the others still work.
    public string? ApiKey { get; set; }
}
