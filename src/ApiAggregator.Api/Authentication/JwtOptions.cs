using System.ComponentModel.DataAnnotations;
using System.Text;

namespace ApiAggregator.Api.Authentication;

// Settings for issuing and validating access tokens. Issuer, audience and lifetime live in
// appsettings.json; the signing key is a secret and comes from user-secrets or environment
// variables (in Development a random key is generated when none is configured).
public sealed class JwtOptions : IValidatableObject
{
    public const string SectionName = "Jwt";

    // HMAC-SHA256 needs a key of at least 256 bits; shorter keys are rejected by the library.
    internal const int MinimumSigningKeyBytes = 32;

    [Required]
    public string Issuer { get; set; } = string.Empty;

    [Required]
    public string Audience { get; set; } = string.Empty;

    public TimeSpan TokenLifetime { get; set; } = TimeSpan.FromHours(1);

    public string? SigningKey { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (TokenLifetime <= TimeSpan.Zero || TokenLifetime > TimeSpan.FromDays(1))
        {
            yield return new ValidationResult(
                $"{nameof(TokenLifetime)} must be greater than zero and at most one day.",
                [nameof(TokenLifetime)]);
        }

        if (string.IsNullOrEmpty(SigningKey) || Encoding.UTF8.GetByteCount(SigningKey) < MinimumSigningKeyBytes)
        {
            yield return new ValidationResult(
                $"{SectionName}:{nameof(SigningKey)} must be set to at least {MinimumSigningKeyBytes} bytes " +
                "(use user-secrets or an environment variable, never appsettings.json).",
                [nameof(SigningKey)]);
        }
    }
}
