namespace ApiAggregator.Infrastructure.Clients;

// Caller-facing reasons a source was not called, shared so every client words them the same way.
internal static class SkipReasons
{
    public const string ApiKeyNotConfigured = "API key is not configured.";
    public const string QueryRequired = "Requires the 'query' parameter.";
    public const string CityRequired = "Requires the 'city' parameter.";
}
