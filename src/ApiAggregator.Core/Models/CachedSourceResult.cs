namespace ApiAggregator.Core.Models;

// Items a source returned on a successful call, and when that call happened.
public sealed record CachedSourceResult(IReadOnlyList<AggregatedItem> Items, DateTimeOffset CachedAt);
