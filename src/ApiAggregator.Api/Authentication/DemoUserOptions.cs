using System.ComponentModel.DataAnnotations;

namespace ApiAggregator.Api.Authentication;

// The single demo account allowed to request a token. Development ships a demo-only account
// in appsettings.Development.json so the app runs with no setup; every other environment must
// configure one, and the app does not start without it, so a deployed instance never runs
// with a known default account.
public sealed class DemoUserOptions
{
    public const string SectionName = "DemoUser";

    [Required(ErrorMessage = "DemoUser:Username is not configured (required outside Development).")]
    public string Username { get; set; } = string.Empty;

    [Required(ErrorMessage = "DemoUser:Password is not configured (required outside Development).")]
    public string Password { get; set; } = string.Empty;
}
