using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ApiAggregator.Tests.Api;

// Hosts the real application for endpoint tests with known test-only auth settings.
// The "Testing" environment skips user-secrets and the API keys are blanked, so no test can
// pick up a developer's real keys or call the real OpenWeatherMap or NewsAPI.
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public const string Username = "test-user";
    public const string Password = "test-password";
    public const string SigningKey = "test-signing-key-that-is-long-enough-for-hs256";
    private const string IssuerAndAudience = "ApiAggregator";

    // Signs a token the way the application does, so tests can vary one property at a time
    // (expiry, signing key) without going through the token endpoint.
    public static string CreateToken(DateTimeOffset expiresAt, string signingKey = SigningKey)
    {
        var issuedAt = expiresAt.AddHours(-1);

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = IssuerAndAudience,
            Audience = IssuerAndAudience,
            Subject = new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, Username)]),
            IssuedAt = issuedAt.UtcDateTime,
            NotBefore = issuedAt.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
                SecurityAlgorithms.HmacSha256),
        });
    }

    public static HttpClient Authorize(HttpClient client)
    {
        ArgumentNullException.ThrowIfNull(client);

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateToken(DateTimeOffset.UtcNow.AddMinutes(10)));
        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Jwt:SigningKey", SigningKey);
        builder.UseSetting("DemoUser:Username", Username);
        builder.UseSetting("DemoUser:Password", Password);
        builder.UseSetting("OpenWeatherMap:ApiKey", string.Empty);
        builder.UseSetting("NewsApi:ApiKey", string.Empty);
    }
}
