namespace ApiAggregator.Core.Models;

// Common shape every external source is mapped into, so items from different APIs
// can be filtered and sorted together.
public sealed record AggregatedItem
{
    public required string Source { get; init; }

    public required string Title { get; init; }

    public string? Description { get; init; }

    // Nullable because not every source has a meaningful publish date.
    public DateTimeOffset? Date { get; init; }

    public string? Category { get; init; }

    public Uri? Url { get; init; }

    // Source-specific data (e.g. temperature, stars) that does not fit the common fields.
    public IReadOnlyDictionary<string, object> Extra { get; init; } = new Dictionary<string, object>();
}
