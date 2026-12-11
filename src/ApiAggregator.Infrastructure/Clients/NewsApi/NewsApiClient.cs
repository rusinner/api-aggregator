using System.Net.Http.Json;
using System.Text.Json;
using ApiAggregator.Core.Interfaces;
using ApiAggregator.Core.Models;
using ApiAggregator.Infrastructure.Options;
using Microsoft.Extensions.Options;

namespace ApiAggregator.Infrastructure.Clients.NewsApi;

// News articles matching the search text, from the NewsAPI "everything" endpoint.
public sealed class NewsApiClient(HttpClient httpClient, IOptions<NewsApiOptions> options) : IExternalApiClient
{
    public const string SourceName = "NewsAPI";

    private const string Category = "news";
    private const string ApiKeyHeader = "X-Api-Key";
    private const string OkStatus = "ok";

    // NewsAPI keeps deleted articles in results with this placeholder title.
    private const string RemovedArticleTitle = "[Removed]";

    private readonly NewsApiOptions _options = options.Value;

    public string Name => SourceName;

    public string? GetSkipReason(AggregationQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            return SkipReasons.ApiKeyNotConfigured;
        }

        return string.IsNullOrWhiteSpace(query.Query) ? SkipReasons.QueryRequired : null;
    }

    public async Task<IReadOnlyList<AggregatedItem>> FetchAsync(AggregationQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        using var request = new HttpRequestMessage(HttpMethod.Get, BuildRequestUri(query.Query!));

        // A header keeps the key out of URLs, logs and proxies.
        request.Headers.Add(ApiKeyHeader, _options.ApiKey);

        using var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            var errorCode = await TryReadErrorCodeAsync(response, cancellationToken).ConfigureAwait(false);
            throw new HttpRequestException(
                $"NewsAPI returned {(int)response.StatusCode} with error code '{errorCode ?? "none"}'.",
                inner: null,
                response.StatusCode);
        }

        var body = await response.Content.ReadFromJsonAsync<NewsApiResponse>(cancellationToken).ConfigureAwait(false);
        if (body?.Status != OkStatus)
        {
            throw new InvalidDataException($"NewsAPI returned status '{body?.Status}' with error code '{body?.Code}'.");
        }

        return [.. (body.Articles ?? []).Where(IsUsable).Select(Map)];
    }

    private Uri BuildRequestUri(string searchText)
    {
        // searchIn: by default NewsAPI also matches the full article body, which returns many
        // articles that only mention the term in passing.
        var path = $"v2/everything?q={Uri.EscapeDataString(searchText)}&searchIn=title,description" +
                   $"&pageSize={_options.PageSize}&sortBy=publishedAt";

        // Without a language NewsAPI mixes every language; leaving it unset keeps that option open.
        if (!string.IsNullOrWhiteSpace(_options.Language))
        {
            path += $"&language={_options.Language}";
        }

        return new Uri(path, UriKind.Relative);
    }

    // Only NewsAPI's machine-readable code is kept for diagnostics; its free-text message is not needed.
    private static async Task<string?> TryReadErrorCodeAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var error = await response.Content.ReadFromJsonAsync<NewsApiResponse>(cancellationToken).ConfigureAwait(false);
            return error?.Code;
        }
        catch (JsonException)
        {
            // Gateways and proxies can answer with HTML; the status code alone is still reported.
            return null;
        }
    }

    private static bool IsUsable(NewsApiArticle article) =>
        !string.IsNullOrWhiteSpace(article.Title) && article.Title != RemovedArticleTitle;

    private static AggregatedItem Map(NewsApiArticle article)
    {
        var extra = new Dictionary<string, object>();
        if (article.Source?.Name is { } sourceName)
        {
            extra["sourceName"] = sourceName;
        }

        if (article.Author is { } author)
        {
            extra["author"] = author;
        }

        return new AggregatedItem
        {
            Source = SourceName,
            Title = article.Title!,
            Description = article.Description,
            Date = article.PublishedAt,
            Category = Category,
            Url = Uri.TryCreate(article.Url, UriKind.Absolute, out var url) ? url : null,
            Extra = extra,
        };
    }
}
