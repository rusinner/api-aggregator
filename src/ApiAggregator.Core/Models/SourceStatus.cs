namespace ApiAggregator.Core.Models;

// Per-source report returned with every response, so callers can see partial failures.
public sealed record SourceStatus
{
    public required string Source { get; init; }

    public required SourceOutcome Outcome { get; init; }

    // Items the source returned, counted before filtering.
    public int ItemCount { get; init; }

    public long DurationMs { get; init; }

    // Short, caller-safe message; full exception details go to the logs only.
    public string? Error { get; init; }
}
