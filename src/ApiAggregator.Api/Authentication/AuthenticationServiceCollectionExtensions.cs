using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace ApiAggregator.Api.Authentication;

// Registers JWT bearer authentication, the token issuer and their settings.
public static class AuthenticationServiceCollectionExtensions
{
    // Tokens are short-lived, so the default five-minute tolerance for clock differences
    // would noticeably extend them; a few seconds is enough for one server.
    private static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(30);

    public static IServiceCollection AddJwtAuthentication(this IServiceCollection services, IHostEnvironment environment)
    {
        services.AddOptions<JwtOptions>()
            .BindConfiguration(JwtOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        if (environment.IsDevelopment())
        {
            // No signing key to configure locally: a random one is generated once per process.
            // Tokens stop working after a restart, which is fine for development, and no key
            // ever needs to be committed. Other environments must configure a real key.
            var developmentKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(JwtOptions.MinimumSigningKeyBytes));
            services.PostConfigure<JwtOptions>(options =>
            {
                if (string.IsNullOrEmpty(options.SigningKey))
                {
                    options.SigningKey = developmentKey;
                }
            });
        }

        services.AddOptions<DemoUserOptions>()
            .BindConfiguration(DemoUserOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<TokenIssuer>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((bearer, jwtOptions) =>
            {
                var options = jwtOptions.Value;
                bearer.MapInboundClaims = false;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = options.Issuer,
                    ValidAudience = options.Audience,
                    IssuerSigningKey = TokenIssuer.CreateSigningKey(options),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ClockSkew = ClockSkew,
                };
            });
        services.AddAuthorization();

        return services;
    }
}
