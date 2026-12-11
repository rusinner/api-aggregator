namespace ApiAggregator.Core.Models;

// Result of calling one external source during an aggregation request.
public enum SourceOutcome
{
    Success,

    // The call was attempted and did not return data (error or timeout).
    Failed,

    // The source was not called because the request lacks the parameter it needs.
    Skipped,
}
