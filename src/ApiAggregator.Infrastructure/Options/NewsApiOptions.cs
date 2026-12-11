using System.ComponentModel.DataAnnotations;

namespace ApiAggregator.Infrastructure.Options;

// NewsAPI settings. ApiKey comes from user-secrets or environment variables, never appsettings.
public sealed class NewsApiOptions : ExternalApiOptions
{
    public const string SectionName = "NewsApi";

    // Optional on purpose: without it the source is reported as skipped and the others still work.
    public string? ApiKey { get; set; }

    // ISO 639-1 code (e.g. "en"); the pattern also guarantees the value is safe to put in the URL.
    [RegularExpression("^[a-z]{2}$")]
    public string? Language { get; set; }

    // NewsAPI caps pageSize at 100.
    [Range(1, 100)]
    public int PageSize { get; set; } = 20;
}
