namespace ApiAggregator.Infrastructure.Clients.GitHub;

// Subset of the GitHub "search repositories" response that we map.
internal sealed record GitHubSearchResponse(int TotalCount, IReadOnlyList<GitHubRepository>? Items);

internal sealed record GitHubRepository(
    string? FullName,
    string? HtmlUrl,
    string? Description,
    int StargazersCount,
    int ForksCount,
    string? Language,
    DateTimeOffset? UpdatedAt);
