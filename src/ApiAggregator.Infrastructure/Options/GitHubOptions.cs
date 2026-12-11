using System.ComponentModel.DataAnnotations;

namespace ApiAggregator.Infrastructure.Options;

// GitHub settings. The search API works anonymously; a token only raises the rate limit.
public sealed class GitHubOptions : ExternalApiOptions
{
    public const string SectionName = "GitHub";

    // Optional: comes from user-secrets or environment variables when used, never appsettings.
    public string? Token { get; set; }

    // GitHub caps per_page at 100.
    [Range(1, 100)]
    public int PageSize { get; set; } = 20;
}
