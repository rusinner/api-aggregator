using System.ComponentModel.DataAnnotations;

namespace ApiAggregator.Infrastructure.Options;

// Settings every external API client needs. Each API binds its own configuration section;
// invalid values stop the application at startup instead of failing on the first request.
public abstract class ExternalApiOptions
{
    [Required]
    public Uri? BaseUrl { get; set; }

    [Range(1, 60)]
    public int TimeoutSeconds { get; set; } = 10;
}
