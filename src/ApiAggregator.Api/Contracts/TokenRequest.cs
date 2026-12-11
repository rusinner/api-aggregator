using System.ComponentModel.DataAnnotations;

namespace ApiAggregator.Api.Contracts;

// Credentials sent to POST /api/auth/token.
public sealed record TokenRequest
{
    [Required]
    [StringLength(100)]
    public string Username { get; init; } = string.Empty;

    [Required]
    [StringLength(200)]
    public string Password { get; init; } = string.Empty;
}
