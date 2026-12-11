using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ApiAggregator.Api.Authentication;

// Checks the demo credentials and issues signed access tokens.
public sealed class TokenIssuer(IOptions<JwtOptions> jwtOptions, IOptions<DemoUserOptions> demoUser, TimeProvider timeProvider)
{
    private readonly JsonWebTokenHandler _tokenHandler = new();

    public IssuedToken? TryIssue(string username, string password)
    {
        if (!AreDemoCredentials(username, password))
        {
            return null;
        }

        var options = jwtOptions.Value;
        var now = timeProvider.GetUtcNow();
        var expiresAt = now + options.TokenLifetime;

        var token = _tokenHandler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = options.Issuer,
            Audience = options.Audience,
            Subject = new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, username)]),
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = new SigningCredentials(CreateSigningKey(options), SecurityAlgorithms.HmacSha256),
        });

        return new IssuedToken(token, expiresAt);
    }

    internal static SymmetricSecurityKey CreateSigningKey(JwtOptions options) =>
        new(Encoding.UTF8.GetBytes(options.SigningKey!));

    // Constant-time comparison of fixed-length hashes, so response time does not reveal how
    // many leading characters matched or how long the real values are.
    private bool AreDemoCredentials(string username, string password)
    {
        var expected = demoUser.Value;
        var usernameMatches = HashesEqual(username, expected.Username);
        var passwordMatches = HashesEqual(password, expected.Password);
        return usernameMatches & passwordMatches;
    }

    private static bool HashesEqual(string actual, string expected) =>
        CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(actual)),
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)));
}

// A signed token and the moment it stops being accepted.
public sealed record IssuedToken(string AccessToken, DateTimeOffset ExpiresAt);
