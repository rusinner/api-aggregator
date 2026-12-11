namespace ApiAggregator.Api.Contracts;

// Access token returned by POST /api/auth/token; send it as "Authorization: Bearer {accessToken}".
public sealed record TokenResponse(string AccessToken, string TokenType, DateTimeOffset ExpiresAt);
