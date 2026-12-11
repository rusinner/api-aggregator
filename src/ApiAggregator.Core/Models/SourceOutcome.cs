namespace ApiAggregator.Core.Models;

// Result of calling one external source during an aggregation request.
public enum SourceOutcome
{
    // Live data from the external API.
    Success,

    // Served from the cache while still fresh; the external API was not called.
    FromCache,

    // The live call failed; the last successful result (older than fresh) was served instead.
    Stale,

    // The call failed and no cached result was available.
    Failed,

    // The source was not called because the request lacks what it needs.
    Skipped,
}
