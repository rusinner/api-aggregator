using System.ComponentModel.DataAnnotations;

namespace ApiAggregator.Api.Authentication;

// The single demo account allowed to request a token. Both values are secrets and come from
// user-secrets or environment variables; the app does not start without them, so it never
// runs with a guessable default account.
public sealed class DemoUserOptions
{
    public const string SectionName = "DemoUser";

    [Required(ErrorMessage = "DemoUser:Username is not configured (set it with dotnet user-secrets).")]
    public string Username { get; set; } = string.Empty;

    [Required(ErrorMessage = "DemoUser:Password is not configured (set it with dotnet user-secrets).")]
    public string Password { get; set; } = string.Empty;
}
