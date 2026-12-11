using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;

namespace ApiAggregator.Tests.Api;

// Token issuing and enforcement on the protected endpoints, through the real HTTP pipeline.
public sealed class AuthenticationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    public static TheoryData<string> ProtectedUrls => ["/api/aggregate?query=dotnet", "/api/stats"];

    [Theory]
    [MemberData(nameof(ProtectedUrls))]
    public async Task Get_ProtectedEndpointWithoutToken_Returns401(string url)
    {
        // Arrange
        var client = factory.CreateClient();

        // Act
        var response = await client.GetAsync(url, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.Should().ContainSingle(header => header.Scheme == "Bearer");
    }

    [Theory]
    [MemberData(nameof(ProtectedUrls))]
    public async Task Get_ProtectedEndpointWithTokenSignedByOtherKey_Returns401(string url)
    {
        // Arrange
        var forged = ApiFactory.CreateToken(DateTimeOffset.UtcNow.AddMinutes(10), "another-key-of-sufficient-length-for-hs256!");
        var client = CreateClientWithToken(forged);

        // Act
        var response = await client.GetAsync(url, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [MemberData(nameof(ProtectedUrls))]
    public async Task Get_ProtectedEndpointWithExpiredToken_Returns401(string url)
    {
        // Arrange: expired beyond the 30-second clock skew tolerance.
        var expired = ApiFactory.CreateToken(DateTimeOffset.UtcNow.AddMinutes(-1));
        var client = CreateClientWithToken(expired);

        // Act
        var response = await client.GetAsync(url, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Get_ProtectedEndpointWithMalformedToken_Returns401()
    {
        // Arrange
        var client = CreateClientWithToken("not-a-jwt");

        // Act
        var response = await client.GetAsync("/api/stats", TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task PostToken_WithDemoCredentials_ReturnsTokenThatOpensProtectedEndpoints()
    {
        // Arrange
        var client = factory.CreateClient();

        // Act
        var tokenResponse = await client.PostAsJsonAsync(
            "/api/auth/token",
            new { username = ApiFactory.Username, password = ApiFactory.Password },
            TestContext.Current.CancellationToken);
        var token = await tokenResponse.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", token.GetProperty("accessToken").GetString());
        var statsResponse = await client.GetAsync("/api/stats", TestContext.Current.CancellationToken);

        // Assert
        tokenResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        token.GetProperty("tokenType").GetString().Should().Be("Bearer");
        token.GetProperty("expiresAt").GetDateTimeOffset().Should().BeCloseTo(DateTimeOffset.UtcNow.AddHours(1), TimeSpan.FromMinutes(1));
        statsResponse.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData(ApiFactory.Username, "wrong-password")]
    [InlineData("wrong-user", ApiFactory.Password)]
    [InlineData("TEST-USER", ApiFactory.Password)]
    public async Task PostToken_WithWrongCredentials_Returns401WithoutSayingWhichPartIsWrong(string username, string password)
    {
        // Arrange
        var client = factory.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync(
            "/api/auth/token",
            new { username, password },
            TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestContext.Current.CancellationToken);
        problem!.Title.Should().Be("Invalid username or password.");
    }

    [Fact]
    public async Task PostToken_WithMissingFields_Returns400()
    {
        // Arrange
        var client = factory.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/token", new { username = "" }, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(TestContext.Current.CancellationToken);
        problem!.Errors.Keys.Should().BeEquivalentTo("Username", "Password");
    }

    [Fact]
    public async Task SwaggerDocument_MarksOnlyProtectedEndpointsAsSecured()
    {
        // Arrange: Swagger is served in Development only.
        var client = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Development")).CreateClient();

        // Act
        var document = await client.GetFromJsonAsync<JsonElement>("/swagger/v1/swagger.json", TestContext.Current.CancellationToken);

        // Assert
        var paths = document.GetProperty("paths");
        document.GetProperty("components").GetProperty("securitySchemes").GetProperty("Bearer")
            .GetProperty("scheme").GetString().Should().Be("bearer");
        IsSecured(paths, "/api/aggregate", "get").Should().BeTrue();
        IsSecured(paths, "/api/stats", "get").Should().BeTrue();
        IsSecured(paths, "/api/auth/token", "post").Should().BeFalse();
    }

    private static bool IsSecured(JsonElement paths, string path, string method) =>
        paths.GetProperty(path).GetProperty(method).TryGetProperty("security", out var security) &&
        security.GetArrayLength() > 0;

    private HttpClient CreateClientWithToken(string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
