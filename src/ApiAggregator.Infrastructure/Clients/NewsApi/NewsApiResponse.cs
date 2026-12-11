namespace ApiAggregator.Infrastructure.Clients.NewsApi;

// Subset of the NewsAPI "everything" response. Status, Code and Message are only set on errors.
internal sealed record NewsApiResponse(
    string? Status,
    string? Code,
    string? Message,
    IReadOnlyList<NewsApiArticle>? Articles);

internal sealed record NewsApiArticle(
    NewsApiArticleSource? Source,
    string? Author,
    string? Title,
    string? Description,
    string? Url,
    DateTimeOffset? PublishedAt);

internal sealed record NewsApiArticleSource(string? Id, string? Name);
