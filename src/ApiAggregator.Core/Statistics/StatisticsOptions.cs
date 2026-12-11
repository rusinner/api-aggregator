using System.ComponentModel.DataAnnotations;

namespace ApiAggregator.Core.Statistics;

// Bucket thresholds and sample retention for request statistics.
// fast: < FastThresholdMs; average: FastThresholdMs..SlowThresholdMs; slow: > SlowThresholdMs.
public sealed class StatisticsOptions : IValidatableObject
{
    public const string SectionName = "Statistics";

    [Range(1, 60_000)]
    public int FastThresholdMs { get; set; } = 100;

    [Range(1, 60_000)]
    public int SlowThresholdMs { get; set; } = 200;

    // Timestamped samples kept per API for recent-average analysis; bounded so memory stays flat.
    [Range(1, 100_000)]
    public int MaxSamplesPerApi { get; set; } = 1_000;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (FastThresholdMs >= SlowThresholdMs)
        {
            yield return new ValidationResult(
                $"{nameof(FastThresholdMs)} must be lower than {nameof(SlowThresholdMs)}.",
                [nameof(FastThresholdMs), nameof(SlowThresholdMs)]);
        }
    }
}
