using ApiAggregator.Api.Authentication;
using Microsoft.Extensions.Configuration;

namespace ApiAggregator.Tests.Api;

// Guards the committed configuration files: the demo account exists for Development only,
// so no other environment can start with a known default account.
public sealed class DemoAccountConfigurationTests
{
    private static readonly string ApiProjectDirectory = FindApiProjectDirectory();

    [Fact]
    public void DevelopmentSettings_ProvideDemoAccount()
    {
        // Arrange
        var configuration = Load("appsettings.json", "appsettings.Development.json");

        // Act
        var demoUser = configuration.GetSection(DemoUserOptions.SectionName).Get<DemoUserOptions>();

        // Assert
        demoUser.Should().NotBeNull();
        demoUser!.Username.Should().Be("demo");
        demoUser.Password.Should().Be("demo-password");
    }

    [Fact]
    public void BaseSettings_DoNotContainDemoAccountOrSigningKey()
    {
        // Arrange
        var configuration = Load("appsettings.json");

        // Act
        var demoUser = configuration.GetSection(DemoUserOptions.SectionName);
        var signingKey = configuration[$"{JwtOptions.SectionName}:{nameof(JwtOptions.SigningKey)}"];

        // Assert
        demoUser.Exists().Should().BeFalse();
        signingKey.Should().BeNull();
    }

    private static IConfiguration Load(params string[] files)
    {
        var builder = new ConfigurationBuilder().SetBasePath(ApiProjectDirectory);
        foreach (var file in files)
        {
            builder.AddJsonFile(file, optional: false);
        }

        return builder.Build();
    }

    // Reads the files from the source tree, not the build output, so the test checks exactly
    // what is committed.
    private static string FindApiProjectDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ApiAggregator.sln")))
        {
            directory = directory.Parent;
        }

        return directory is null
            ? throw new InvalidOperationException("Could not find the repository root.")
            : Path.Combine(directory.FullName, "src", "ApiAggregator.Api");
    }
}
