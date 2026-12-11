using System.Net.Http.Headers;
using System.Net.Http.Json;
using ApiAggregator.Core.Interfaces;
using ApiAggregator.Core.Models;
using ApiAggregator.Infrastructure.Options;
using Microsoft.Extensions.Options;

namespace ApiAggregator.Infrastructure.Clients.GitHub;

// Repositories matching the search text, from the GitHub REST search API, in GitHub's best-match order.
public sealed class GitHubClient(HttpClient httpClient, IOptions<GitHubOptions> options) : IExternalApiClient
{
    public const string SourceName = "GitHub";

    private const string Category = "repository";
    private const string MediaType = "application/vnd.github+json";

    // Pinning the REST API version protects the mapping from breaking changes.
    private const string ApiVersionHeader = "X-GitHub-Api-Version";
    private const string ApiVersion = "2022-11-28";

    private readonly GitHubOptions _options = options.Value;

    public string Name => SourceName;

    // No key check: anonymous access is allowed, so only the search text is required.
    public string? GetSkipReason(AggregationQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        return string.IsNullOrWhiteSpace(query.Query) ? SkipReasons.QueryRequired : null;
    }

    public async Task<IReadOnlyList<AggregatedItem>> FetchAsync(AggregationQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        using var request = CreateRequest(query.Query!);
        using var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);

        // Rate limiting surfaces here as 403/429 and marks the source as failed.
        response.EnsureSuccessStatusCode();

        var body = await response.Content
            .ReadFromJsonAsync<GitHubSearchResponse>(ExternalApiJson.SnakeCase, cancellationToken)
            .ConfigureAwait(false);

        return [.. (body?.Items ?? []).Where(repository => !string.IsNullOrWhiteSpace(repository.FullName)).Select(Map)];
    }

    private HttpRequestMessage CreateRequest(string searchText)
    {
        var request = new HttpRequestMessage(
            HttpMethod.Get,
            new Uri($"search/repositories?q={Uri.EscapeDataString(searchText)}&per_page={_options.PageSize}", UriKind.Relative));

        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(MediaType));
        request.Headers.Add(ApiVersionHeader, ApiVersion);

        if (!string.IsNullOrWhiteSpace(_options.Token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.Token);
        }

        return request;
    }

    private static AggregatedItem Map(GitHubRepository repository)
    {
        var extra = new Dictionary<string, object>
        {
            ["stars"] = repository.StargazersCount,
            ["forks"] = repository.ForksCount,
        };

        if (repository.Language is { } language)
        {
            extra["language"] = language;
        }

        return new AggregatedItem
        {
            Source = SourceName,
            Title = repository.FullName!,
            Description = repository.Description,
            Date = repository.UpdatedAt,
            Category = Category,
            Url = Uri.TryCreate(repository.HtmlUrl, UriKind.Absolute, out var url) ? url : null,
            Extra = extra,
        };
    }
}
