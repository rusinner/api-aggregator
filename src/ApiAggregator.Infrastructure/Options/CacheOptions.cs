using System.ComponentModel.DataAnnotations;

namespace ApiAggregator.Infrastructure.Options;

// Lifetimes and size of the per-source result cache.
public sealed class CacheOptions : IValidatableObject
{
    public const string SectionName = "Cache";

    // How long a result replaces the external call.
    public TimeSpan FreshTtl { get; set; } = TimeSpan.FromMinutes(5);

    // How long a result stays available as a fallback when the external call fails.
    // Must outlive FreshTtl, otherwise there would never be anything to fall back to.
    public TimeSpan StaleTtl { get; set; } = TimeSpan.FromHours(1);

    // Cache keys come from user input (query, city), so the number of entries is bounded
    // to keep memory use predictable.
    [Range(1, 100_000)]
    public int MaxEntries { get; set; } = 1_000;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (FreshTtl <= TimeSpan.Zero)
        {
            yield return new ValidationResult($"{nameof(FreshTtl)} must be greater than zero.", [nameof(FreshTtl)]);
        }

        if (StaleTtl <= FreshTtl)
        {
            yield return new ValidationResult(
                $"{nameof(StaleTtl)} must be longer than {nameof(FreshTtl)}.",
                [nameof(StaleTtl), nameof(FreshTtl)]);
        }
    }
}
