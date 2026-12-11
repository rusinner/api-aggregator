namespace ApiAggregator.Core.Models;

// Per-source report returned with every response, so callers can see partial failures.
public sealed record SourceStatus
{
    public required string Source { get; init; }

    public required SourceOutcome Outcome { get; init; }

    // Items the source returned, counted before filtering.
    public int ItemCount { get; init; }

    public long DurationMs { get; init; }

    // Why the source failed, fell back to stale data or was skipped; null on success.
    // Short and caller-safe: full exception details go to the logs only.
    public string? Message { get; init; }

    // When the served data was fetched; set only for FromCache and Stale, so callers can
    // judge how old the data is.
    public DateTimeOffset? CachedAt { get; init; }
}
