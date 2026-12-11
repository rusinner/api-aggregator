using ApiAggregator.Core.Models;

namespace ApiAggregator.Infrastructure.Caching;

// Builds cache keys from the source name and only the parameters sent to the external APIs.
// Category, dates and sorting are applied after fetching, so they are left out: requests
// that differ only in those reuse the same cached data.
internal static class SourceCacheKey
{
    private static readonly char[] Whitespace = [' ', '\t', '\r', '\n'];

    public static string For(string source, AggregationQuery query) =>
        $"{source}|query={Normalize(query.Query)}|city={Normalize(query.City)}";

    // Case and spacing do not change what the external APIs return, so "  DotNet " and
    // "dotnet" share one entry.
    private static string Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : string.Join(' ', value.Split(Whitespace, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
}
