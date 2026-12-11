using System.ComponentModel.DataAnnotations;

namespace ApiAggregator.Infrastructure.Options;

// Settings every external API client needs: where to call and how hard to try.
// Each API binds its own configuration section; invalid values stop the application at
// startup instead of failing on the first request.
public abstract class ExternalApiOptions : IValidatableObject
{
    private static readonly TimeSpan MaxTotalTimeout = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan MinAttemptTimeout = TimeSpan.FromMilliseconds(10);
    private static readonly TimeSpan MaxRetryBaseDelay = TimeSpan.FromSeconds(10);

    // The circuit breaker samples over this window; Polly requires it to be at least twice
    // the attempt timeout, which caps AttemptTimeout at half of it.
    internal static readonly TimeSpan CircuitBreakerSamplingDuration = TimeSpan.FromSeconds(30);

    [Required]
    public Uri? BaseUrl { get; set; }

    // Upper bound for one source call, all retries included.
    public TimeSpan TotalTimeout { get; set; } = TimeSpan.FromSeconds(10);

    // Upper bound for a single HTTP attempt; a slow attempt is cancelled and retried.
    public TimeSpan AttemptTimeout { get; set; } = TimeSpan.FromSeconds(3);

    // Polly requires at least one retry when the retry strategy is present.
    [Range(1, 5)]
    public int MaxRetryAttempts { get; set; } = 2;

    // First retry delay; later ones grow exponentially, with jitter.
    public TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromMilliseconds(500);

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (TotalTimeout <= TimeSpan.Zero || TotalTimeout > MaxTotalTimeout)
        {
            yield return new ValidationResult(
                $"{nameof(TotalTimeout)} must be greater than zero and at most {MaxTotalTimeout}.",
                [nameof(TotalTimeout)]);
        }

        if (AttemptTimeout < MinAttemptTimeout || AttemptTimeout * 2 > CircuitBreakerSamplingDuration)
        {
            yield return new ValidationResult(
                $"{nameof(AttemptTimeout)} must be between {MinAttemptTimeout} and {CircuitBreakerSamplingDuration / 2}.",
                [nameof(AttemptTimeout)]);
        }

        if (AttemptTimeout >= TotalTimeout)
        {
            yield return new ValidationResult(
                $"{nameof(AttemptTimeout)} must be shorter than {nameof(TotalTimeout)}.",
                [nameof(AttemptTimeout), nameof(TotalTimeout)]);
        }

        if (RetryBaseDelay < TimeSpan.Zero || RetryBaseDelay > MaxRetryBaseDelay)
        {
            yield return new ValidationResult(
                $"{nameof(RetryBaseDelay)} must be between zero and {MaxRetryBaseDelay}.",
                [nameof(RetryBaseDelay)]);
        }
    }
}
