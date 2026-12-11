using System.ComponentModel.DataAnnotations;

namespace ApiAggregator.Core.Statistics;

// When and how the background check compares recent response times with the overall average.
public sealed class AnomalyDetectionOptions : IValidatableObject
{
    public const string SectionName = "AnomalyDetection";

    public TimeSpan CheckInterval { get; set; } = TimeSpan.FromMinutes(1);

    public TimeSpan RecentWindow { get; set; } = TimeSpan.FromMinutes(5);

    // The recent average must be more than this much higher than the overall average.
    [Range(1, 1_000)]
    public int ThresholdPercent { get; set; } = 50;

    // One slow call in a quiet window would otherwise be reported as an anomaly.
    [Range(1, 1_000)]
    public int MinimumRecentSamples { get; set; } = 3;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (CheckInterval < TimeSpan.FromSeconds(1))
        {
            yield return new ValidationResult($"{nameof(CheckInterval)} must be at least one second.", [nameof(CheckInterval)]);
        }

        if (RecentWindow <= TimeSpan.Zero)
        {
            yield return new ValidationResult($"{nameof(RecentWindow)} must be greater than zero.", [nameof(RecentWindow)]);
        }
    }
}
